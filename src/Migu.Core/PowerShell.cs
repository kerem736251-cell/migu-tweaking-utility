using System.Diagnostics;
using System.Security.Principal;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace Migu.Core;

/// <summary>
/// Runs PowerShell scripts that end with <c>Out-Json</c>. Scripts that change system-wide settings run
/// elevated through a UAC prompt; the app itself runs as a normal user.
/// </summary>
public static class PowerShell
{
    static readonly string Exe = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");

    public static readonly string Engine = LoadEngine();
    static string LoadEngine()
    {
        using var s = typeof(PowerShell).Assembly.GetManifestResourceStream("engine.ps1")!;
        using var r = new StreamReader(s);
        return r.ReadToEnd();
    }

    static bool? _admin;
    public static bool IsAdmin => _admin ??= new WindowsPrincipal(WindowsIdentity.GetCurrent()).IsInRole(WindowsBuiltInRole.Administrator);

    /// <summary>Embeds a value so the script can read it without any quoting problems.</summary>
    public static string JsonArg(object? value)
    {
        var b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value, Json.Options)));
        return $"([System.Text.Encoding]::UTF8.GetString([System.Convert]::FromBase64String('{b64}')) | ConvertFrom-Json)";
    }

    /// <summary>Single-quoted PowerShell string literal.</summary>
    public static string Str(string s) => "'" + s.Replace("'", "''") + "'";

    const string Prelude = """
        $ErrorActionPreference = 'Stop'
        $ProgressPreference = 'SilentlyContinue'
        [Console]::OutputEncoding = [System.Text.Encoding]::UTF8
        """;

    public static async Task<JsonNode?> RunJson(string body, bool elevated = false, int timeoutSec = 120, CancellationToken ct = default)
    {
        var dir = Directory.CreateDirectory(Path.Combine(Paths.Work, "ps-" + Guid.NewGuid().ToString("N")[..10])).FullName;
        var outFile = Path.Combine(dir, "out.json");
        var script = Path.Combine(dir, "run.ps1");
        var text = $$"""
            {{Prelude}}
            $__out = {{Str(outFile)}}
            function Out-Json($v) { $j = ConvertTo-Json -InputObject $v -Depth 12 -Compress; [System.IO.File]::WriteAllText($__out, $j, (New-Object System.Text.UTF8Encoding $false)) }
            try {
            {{body}}
            } catch {
              Out-Json @{ __error = $_.Exception.Message }
            }
            """;
        await File.WriteAllTextAsync(script, text, new UTF8Encoding(true), ct);
        try
        {
            var needUac = elevated && !IsAdmin;
            var psi = new ProcessStartInfo(Exe)
            {
                UseShellExecute = needUac,
                CreateNoWindow = true,
                WindowStyle = ProcessWindowStyle.Hidden,
                RedirectStandardError = !needUac,
                RedirectStandardOutput = !needUac,
            };
            if (needUac) psi.Verb = "runas";
            foreach (var a in new[] { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-File", script }) psi.ArgumentList.Add(a);
            Process proc;
            try { proc = Process.Start(psi)!; }
            catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223)
            {
                throw new MiguException("ELEVATION_CANCELLED", "Administrator permission was declined.");
            }
            string stderr = "";
            Task<string>? errTask = needUac ? null : proc.StandardError.ReadToEndAsync(ct);
            if (!needUac) _ = proc.StandardOutput.ReadToEndAsync(ct);
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(timeoutSec));
            try { await proc.WaitForExitAsync(cts.Token); }
            catch (OperationCanceledException) { try { proc.Kill(true); } catch { } throw new MiguException("TIMEOUT", $"The operation timed out after {timeoutSec} s."); }
            if (errTask != null) stderr = await errTask;
            if (!File.Exists(outFile)) throw new MiguException("NO_RESULT", string.IsNullOrWhiteSpace(stderr) ? "The operation produced no result." : stderr.Trim());
            var json = (await File.ReadAllTextAsync(outFile, ct)).Trim().TrimStart('﻿');
            var node = string.IsNullOrEmpty(json) ? null : JsonNode.Parse(json);
            if (node is JsonObject o && o["__error"] is { } err) throw new MiguException("SCRIPT_ERROR", err.ToString());
            return node;
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    /// <summary>PowerShell serializes a single item as an object rather than an array.</summary>
    public static IEnumerable<JsonNode> AsArray(JsonNode? n) => n switch
    {
        null => Array.Empty<JsonNode>(),
        JsonArray a => a.Where(x => x != null).Select(x => x!),
        _ => new[] { n },
    };

    public static string S(this JsonNode? n, string key) => n?[key]?.ToString() ?? "";
    public static long L(this JsonNode? n, string key) { var v = n?[key]; if (v == null) return 0; try { return (long)v.GetValue<double>(); } catch { return long.TryParse(v.ToString(), out var x) ? x : 0; } }
    public static bool B(this JsonNode? n, string key) { var v = n?[key]; if (v == null) return false; try { return v.GetValue<bool>(); } catch { return v.ToString().Equals("true", StringComparison.OrdinalIgnoreCase); } }
}
