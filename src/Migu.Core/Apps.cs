using System.Diagnostics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Migu.Core;

public sealed class AppxApp
{
    public string Name { get; set; } = "";
    public string FullName { get; set; } = "";
    public string FamilyName { get; set; } = "";
    public string Version { get; set; } = "";
    public string Publisher { get; set; } = "";
    public string InstallLocation { get; set; } = "";
    public bool Removed { get; set; }
}

public sealed record StartupItem(string Id, string Name, string Command, string Source, bool Enabled, bool Admin);
public sealed record OptionalFeature(string Name, string Caption, string State);

/// <summary>Preinstalled apps (Appx), startup entries and optional Windows features.</summary>
public static class Apps
{
    static string AppBackup(string name) => Path.Combine(Paths.AppBackups, Regex.Replace(name, "[^a-zA-Z0-9_.-]", "_") + ".json");

    public static async Task<List<AppxApp>> ListApps()
    {
        var r = await PowerShell.RunJson("""
            $list = Get-AppxPackage | Where-Object { -not $_.IsFramework -and -not $_.NonRemovable -and $_.SignatureKind -ne 'Developer' } |
              Select-Object Name, PackageFullName, PackageFamilyName, @{n='Version';e={[string]$_.Version}}, Publisher, InstallLocation
            Out-Json @($list)
            """, timeoutSec: 60);
        var installed = PowerShell.AsArray(r).Select(p => new AppxApp
        {
            Name = p.S("Name"), FullName = p.S("PackageFullName"), FamilyName = p.S("PackageFamilyName"), Version = p.S("Version"),
            Publisher = Regex.Replace(p.S("Publisher"), "^CN=([^,]+).*$", "$1"), InstallLocation = p.S("InstallLocation"),
        }).ToList();
        // Also list apps this utility removed, so they can be restored.
        var removed = new List<AppxApp>();
        foreach (var f in Directory.GetFiles(Paths.AppBackups, "*.json"))
        {
            try
            {
                var b = JsonSerializer.Deserialize<AppxApp>(File.ReadAllText(f), Json.Options)!;
                if (installed.All(i => i.Name != b.Name)) { b.Removed = true; removed.Add(b); }
                else File.Delete(f);
            }
            catch { }
        }
        return installed.Concat(removed).OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    public static async Task<List<OpResult>> RemoveApps(IReadOnlyList<AppxApp> apps)
    {
        var r = PowerShell.AsArray(await PowerShell.RunJson($$"""
            $res = @()
            foreach ($a in @({{PowerShell.JsonArg(apps.Select(a => a.FullName))}})) {
              try { Remove-AppxPackage -Package $a; $res += @{ n = $a; ok = $true } } catch { $res += @{ n = $a; ok = $false; e = $_.Exception.Message } }
            }
            Out-Json $res
            """, timeoutSec: 300)).ToList();
        var results = new List<OpResult>();
        foreach (var app in apps)
        {
            var x = r.FirstOrDefault(i => i.S("n") == app.FullName);
            var ok = x.B("ok");
            var err = x?["e"]?.ToString();
            if (ok) File.WriteAllText(AppBackup(app.Name), JsonSerializer.Serialize(app, Json.Options));
            Log.Write(ok ? LogLevel.Success : LogLevel.Error, "apps", ok ? $"Removed app {app.Name}" : $"Could not remove {app.Name}", ok ? "log.appRemoved" : "log.appRemoveFailed", new() { ["name"] = app.Name }, err);
            results.Add(new OpResult(app.Name, ok, err));
        }
        return results;
    }

    /// <summary>Re-registers the app from its system copy; falls back to its Microsoft Store page. Returns true if restored.</summary>
    public static async Task<bool> RestoreApp(AppxApp app)
    {
        var r = await PowerShell.RunJson($$"""
            $manifest = $null
            $loc = {{PowerShell.Str(app.InstallLocation)}}
            if ($loc -and (Test-Path -LiteralPath (Join-Path $loc 'AppxManifest.xml'))) { $manifest = Join-Path $loc 'AppxManifest.xml' }
            if (-not $manifest) {
              $cand = Get-ChildItem -LiteralPath "$env:ProgramFiles\WindowsApps" -Directory -Filter ({{PowerShell.Str(app.Name)}} + '_*') -ErrorAction SilentlyContinue | Sort-Object Name -Descending | Select-Object -First 1
              if ($cand) { $manifest = Join-Path $cand.FullName 'AppxManifest.xml' }
            }
            if (-not $manifest) { Out-Json @{ ok = $false; e = 'nofiles' }; return }
            try { Add-AppxPackage -DisableDevelopmentMode -Register $manifest; Out-Json @{ ok = $true } } catch { Out-Json @{ ok = $false; e = $_.Exception.Message } }
            """, timeoutSec: 180);
        if (r.B("ok"))
        {
            try { File.Delete(AppBackup(app.Name)); } catch { }
            Log.Write(LogLevel.Success, "apps", $"Restored app {app.Name}", "log.appRestored", new() { ["name"] = app.Name });
            return true;
        }
        Process.Start(new ProcessStartInfo($"ms-windows-store://pdp/?PFN={Uri.EscapeDataString(app.FamilyName)}") { UseShellExecute = true });
        Log.Write(LogLevel.Warning, "apps", $"Opened Microsoft Store to reinstall {app.Name}", "log.appStore", new() { ["name"] = app.Name }, r.S("e"));
        return false;
    }

    // ------------------------------------------------------------------ startup

    static readonly Dictionary<string, (string Key, bool Admin)> Approved = new()
    {
        ["HKCU"] = (@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", false),
        ["HKLM"] = (@"HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", true),
        ["HKLM32"] = (@"HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32", true),
        ["UserFolder"] = (@"HKCU:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", false),
        ["CommonFolder"] = (@"HKLM:\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\StartupFolder", true),
    };

    public static async Task<List<StartupItem>> ListStartup()
    {
        string K(string s) => PowerShell.Str(Approved[s].Key);
        var r = await PowerShell.RunJson($$"""
            $res = @()
            function Approved($key, $name) {
              $v = (Get-ItemProperty -LiteralPath $key -Name $name -ErrorAction SilentlyContinue).$name
              if ($null -eq $v -or $v.Length -lt 1) { return $true }
              return (($v[0] % 2) -eq 0)
            }
            $runs = @(
              @('HKCU', 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Run', {{K("HKCU")}}),
              @('HKLM', 'HKLM:\Software\Microsoft\Windows\CurrentVersion\Run', {{K("HKLM")}}),
              @('HKLM32', 'HKLM:\Software\WOW6432Node\Microsoft\Windows\CurrentVersion\Run', {{K("HKLM32")}})
            )
            foreach ($r in $runs) {
              $item = Get-Item -LiteralPath $r[1] -ErrorAction SilentlyContinue
              if (-not $item) { continue }
              foreach ($n in $item.GetValueNames()) {
                if (-not $n) { continue }
                $res += @{ name = $n; command = [string]$item.GetValue($n); source = $r[0]; enabled = (Approved $r[2] $n) }
              }
            }
            $folders = @(
              @('UserFolder', [Environment]::GetFolderPath('Startup'), {{K("UserFolder")}}),
              @('CommonFolder', [Environment]::GetFolderPath('CommonStartup'), {{K("CommonFolder")}})
            )
            foreach ($f in $folders) {
              if (-not (Test-Path -LiteralPath $f[1])) { continue }
              foreach ($file in Get-ChildItem -LiteralPath $f[1] -File -ErrorAction SilentlyContinue | Where-Object { $_.Name -ne 'desktop.ini' }) {
                $res += @{ name = $file.Name; command = $file.FullName; source = $f[0]; enabled = (Approved $f[2] $file.Name) }
              }
            }
            Out-Json $res
            """);
        return PowerShell.AsArray(r).Select(x => new StartupItem($"{x.S("source")}:{x.S("name")}", x.S("name"), x.S("command"), x.S("source"), x.B("enabled"), Approved[x.S("source")].Admin))
            .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Same mechanism Task Manager uses: a StartupApproved flag; the entry itself is untouched.</summary>
    public static async Task SetStartup(StartupItem item, bool enabled)
    {
        var (key, admin) = Approved[item.Source];
        await PowerShell.RunJson($$"""
            $key = {{PowerShell.Str(key)}}
            if (-not (Test-Path -LiteralPath $key)) { New-Item -Path $key -Force | Out-Null }
            $bytes = New-Object byte[] 12
            $bytes[0] = {{(enabled ? 2 : 3)}}
            {{(enabled ? "" : "[BitConverter]::GetBytes([DateTime]::Now.ToFileTime()).CopyTo($bytes, 4)")}}
            New-ItemProperty -LiteralPath $key -Name {{PowerShell.Str(item.Name)}} -PropertyType Binary -Value $bytes -Force | Out-Null
            Out-Json $true
            """, elevated: admin);
        Log.Write(LogLevel.Success, "apps", $"{(enabled ? "Enabled" : "Disabled")} startup item {item.Name}", enabled ? "log.startupEnabled" : "log.startupDisabled", new() { ["name"] = item.Name });
    }

    // ------------------------------------------------------------------ optional features

    public static async Task<List<OptionalFeature>> ListFeatures()
    {
        var r = await PowerShell.RunJson("Out-Json @(Get-CimInstance Win32_OptionalFeature | Select-Object Name, Caption, InstallState)", timeoutSec: 90);
        static string St(long n) => n switch { 1 => "enabled", 2 => "disabled", 3 => "absent", _ => "unknown" };
        return PowerShell.AsArray(r)
            .Select(f => new OptionalFeature(f.S("Name"), string.IsNullOrEmpty(f.S("Caption")) ? f.S("Name") : f.S("Caption"), St(f.L("InstallState"))))
            .Where(f => f.State != "absent").OrderBy(f => f.Caption, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Returns true if Windows needs a restart to finish.</summary>
    public static async Task<bool> SetFeature(string name, bool enabled)
    {
        var r = await PowerShell.RunJson($"$r = {(enabled ? "Enable" : "Disable")}-WindowsOptionalFeature -Online -FeatureName {PowerShell.Str(name)} -NoRestart {(enabled ? "-All" : "")}\nOut-Json @{{ restart = [bool]$r.RestartNeeded }}", elevated: true, timeoutSec: 600);
        Log.Write(LogLevel.Success, "apps", $"{(enabled ? "Enabled" : "Disabled")} Windows feature {name}", enabled ? "log.featureEnabled" : "log.featureDisabled", new() { ["name"] = name });
        return r.B("restart");
    }
}
