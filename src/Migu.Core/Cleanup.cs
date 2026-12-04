using System.Text.RegularExpressions;

namespace Migu.Core;

public sealed record CleanupFile(string Path, long Bytes);
public sealed record CleanupScan(string Id, bool Admin, bool Partial, List<string> Roots, long Bytes, int Files, List<CleanupFile> Preview);
public sealed record CleanupResult(string Id, long FreedBytes, int Deleted, int Skipped, string? Error = null);

/// <summary>
/// System cleanup. A scan lists exactly which files would be removed; deletion only touches files from that scan,
/// re-checks that each path is still inside its category root and never follows links or junctions.
/// </summary>
public static class Cleanup
{
    public static readonly string[] CategoryIds = { "userTemp", "winTemp", "wuCache", "doCache", "dxShader", "nvShader", "amdShader", "thumbCache", "crashDumps", "winLogs", "browserCache", "recycleBin",
        "prefetch", "kernelDumps", "memoryDump", "gameLogs", "launcherCache", "appCache", "steamShader", "oldDrivers" };

    static string Local => Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
    static string Win => Environment.GetFolderPath(Environment.SpecialFolder.Windows);
    static string ProgramData => Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData);

    sealed record Cat(string Id, bool Admin, Func<IEnumerable<string>> Roots, Func<string, bool>? Filter = null, TimeSpan? MinAge = null, int MaxDepth = 24);

    static string Roaming => Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);

    static string? SteamPath()
    {
        try { return (Microsoft.Win32.Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string)?.Replace('/', '\\'); }
        catch { return null; }
    }

    /// <summary>Logs and crash reports of games and launchers, including every Unreal Engine game's Saved\Logs and Saved\Crashes.</summary>
    static IEnumerable<string> GameLogRoots()
    {
        foreach (var d in SafeDirs(Local))
        {
            yield return Path.Combine(Local, d, "Saved", "Logs");
            yield return Path.Combine(Local, d, "Saved", "Crashes");
        }
        yield return Path.Combine(Local, "CrashReportClient");
        yield return Path.Combine(Local, "Riot Games", "Riot Client", "Logs");
        yield return Path.Combine(Local, "Battle.net", "Logs");
        yield return Path.Combine(ProgramData, "Battle.net", "Setup", "Logs");
        if (SteamPath() is { } st) { yield return Path.Combine(st, "logs"); yield return Path.Combine(st, "dumps"); }
    }

    static IEnumerable<string> LauncherCacheRoots()
    {
        yield return Path.Combine(Local, "Steam", "htmlcache");
        if (SteamPath() is { } st) yield return Path.Combine(st, "appcache", "httpcache");
        var epic = Path.Combine(Local, "EpicGamesLauncher", "Saved");
        foreach (var d in SafeDirs(epic).Where(d => d.StartsWith("webcache", StringComparison.OrdinalIgnoreCase))) yield return Path.Combine(epic, d);
        yield return Path.Combine(Local, "Battle.net", "Cache");
        yield return Path.Combine(Local, "Battle.net", "BrowserCache");
        yield return Path.Combine(Local, "Riot Games", "Riot Client", "Data", "Cache");
    }

    static IEnumerable<string> AppCacheRoots()
    {
        foreach (var app in new[] { "discord", "discordptb", "discordcanary" })
            foreach (var c in new[] { "Cache", "Code Cache", "GPUCache", "DawnCache", "DawnGraphiteCache" })
                yield return Path.Combine(Roaming, app, c);
        yield return Path.Combine(Local, "Spotify", "Data");
        yield return Path.Combine(Roaming, "Spotify", "Browser", "Cache");
    }

    static IEnumerable<string> SafeDirs(string p) { try { return Directory.GetDirectories(p).Select(Path.GetFileName)!; } catch { return Array.Empty<string>(); } }

    static IEnumerable<string> BrowserCacheRoots()
    {
        var chromium = new[]
        {
            Path.Combine(Local, "Google", "Chrome", "User Data"), Path.Combine(Local, "Microsoft", "Edge", "User Data"),
            Path.Combine(Local, "BraveSoftware", "Brave-Browser", "User Data"), Path.Combine(Local, "Vivaldi", "User Data"),
        };
        foreach (var b in chromium.Where(Directory.Exists))
        {
            foreach (var prof in SafeDirs(b).Where(p => p == "Default" || Regex.IsMatch(p, @"^Profile \d+$")))
                foreach (var c in new[] { "Cache", "Code Cache", "GPUCache", Path.Combine("Service Worker", "CacheStorage") })
                    yield return Path.Combine(b, prof, c);
            yield return Path.Combine(b, "ShaderCache");
            yield return Path.Combine(b, "GrShaderCache");
        }
        foreach (var o in new[] { "Opera Stable", "Opera GX Stable" }) yield return Path.Combine(Local, "Opera Software", o, "Cache");
        var ff = Path.Combine(Local, "Mozilla", "Firefox", "Profiles");
        foreach (var p in SafeDirs(ff)) yield return Path.Combine(ff, p, "cache2");
    }

    static readonly Cat[] Cats =
    {
        new("userTemp", false, () => new[] { Path.GetTempPath() }, null, TimeSpan.FromHours(1)),
        new("winTemp", true, () => new[] { Path.Combine(Win, "Temp") }, null, TimeSpan.FromHours(1)),
        new("wuCache", true, () => new[] { Path.Combine(Win, "SoftwareDistribution", "Download") }),
        new("dxShader", false, () => new[] { Path.Combine(Local, "D3DSCache") }),
        new("nvShader", false, () => new[]
        {
            Path.Combine(Local, "NVIDIA", "DXCache"), Path.Combine(Local, "NVIDIA", "GLCache"),
            Path.Combine(Local + "Low", "NVIDIA", "PerDriverVersion", "DXCache"), Path.Combine(Local + "Low", "NVIDIA", "PerDriverVersion", "GLCache"),
        }),
        new("amdShader", false, () => new[] { "DxCache", "DxcCache", "GLCache", "VkCache" }.Select(d => Path.Combine(Local, "AMD", d))),
        new("thumbCache", false, () => new[] { Path.Combine(Local, "Microsoft", "Windows", "Explorer") }, n => Regex.IsMatch(n, @"^(thumbcache|iconcache)_.*\.db$", RegexOptions.IgnoreCase)),
        new("crashDumps", false, () => new[] { Path.Combine(Local, "CrashDumps"), Path.Combine(Local, "Microsoft", "Windows", "WER") }),
        new("winLogs", true, () => new[]
        {
            Path.Combine(Win, "Logs", "CBS"), Path.Combine(Win, "Logs", "DISM"), Path.Combine(Win, "Logs", "MoSetup"),
            Path.Combine(ProgramData, "Microsoft", "Windows", "WER", "ReportArchive"), Path.Combine(ProgramData, "Microsoft", "Windows", "WER", "ReportQueue"),
        }, n => Regex.IsMatch(n, @"\.(log|cab|etl|wer|dmp|txt|hdmp|mdmp|xml|csv)$", RegexOptions.IgnoreCase)),
        new("browserCache", false, BrowserCacheRoots),
        new("prefetch", true, () => new[] { Path.Combine(Win, "Prefetch") }, n => n.EndsWith(".pf", StringComparison.OrdinalIgnoreCase)),
        new("kernelDumps", true, () => new[] { Path.Combine(Win, "Minidump"), Path.Combine(Win, "LiveKernelReports") }),
        new("memoryDump", true, () => new[] { Win }, n => n.Equals("MEMORY.DMP", StringComparison.OrdinalIgnoreCase), MaxDepth: 0),
        new("gameLogs", false, GameLogRoots, null, TimeSpan.FromHours(1)),
        new("launcherCache", false, LauncherCacheRoots),
        new("appCache", false, AppCacheRoots),
        new("steamShader", false, () => SteamPath() is { } st ? new[] { Path.Combine(st, "steamapps", "shadercache") } : Array.Empty<string>()),
    };

    static readonly Dictionary<string, (List<CleanupFile> Files, List<string> Roots)> LastScan = new();

    static void Walk(string root, Cat cat, List<CleanupFile> outList, ref bool partial, int depth = 0)
    {
        if (depth > cat.MaxDepth) return;
        IEnumerable<FileSystemInfo> entries;
        try { entries = new DirectoryInfo(root).EnumerateFileSystemInfos().ToList(); } catch { partial = true; return; }
        var now = DateTime.UtcNow;
        foreach (var e in entries)
        {
            // Never follow symlinks or junctions.
            if (e.Attributes.HasFlag(FileAttributes.ReparsePoint)) continue;
            if (e is DirectoryInfo d) { if (depth < cat.MaxDepth) Walk(d.FullName, cat, outList, ref partial, depth + 1); }
            else if (e is FileInfo f)
            {
                if (cat.Filter != null && !cat.Filter(f.Name)) continue;
                if (cat.MinAge.HasValue && now - f.LastWriteTimeUtc < cat.MinAge.Value) continue;
                outList.Add(new CleanupFile(f.FullName, f.Length));
            }
        }
    }

    static async Task<CleanupScan> ScanRecycleBin()
    {
        var r = await PowerShell.RunJson("""
            $sh = New-Object -ComObject Shell.Application
            $bin = $sh.NameSpace(10)
            $res = @()
            foreach ($i in $bin.Items()) { $res += @{ p = $i.Name; s = [int64]$i.Size } }
            Out-Json $res
            """, timeoutSec: 60);
        var files = PowerShell.AsArray(r).Select(x => new CleanupFile(x.S("p"), x.L("s"))).ToList();
        return new CleanupScan("recycleBin", false, false, new() { "Recycle Bin" }, files.Sum(f => f.Bytes), files.Count, files.Take(200).ToList());
    }

    static async Task<CleanupScan> ScanDeliveryOptimization()
    {
        long bytes = 0;
        try { bytes = (await PowerShell.RunJson("try { $s = Get-DeliveryOptimizationStatus -ErrorAction Stop | Measure-Object -Property FileSize -Sum; Out-Json @{ b = [int64]$s.Sum } } catch { Out-Json @{ b = 0 } }")).L("b"); }
        catch { }
        return new CleanupScan("doCache", true, false, new() { "Delivery Optimization" }, bytes, 0, new());
    }

    /// <summary>
    /// Superseded driver packages in the DriverStore: for each driver (same INF name and provider) every version except
    /// the newest. Deletion uses pnputil without /force, so Windows refuses to remove any package a device still uses.
    /// </summary>
    static async Task<CleanupScan> ScanOldDrivers()
    {
        var r = await PowerShell.RunJson("""
            $all = Get-WindowsDriver -Online -ErrorAction Stop
            $res = @()
            $all | Group-Object { [IO.Path]::GetFileName($_.OriginalFileName) + '|' + $_.ProviderName } | Where-Object Count -gt 1 | ForEach-Object {
              $sorted = $_.Group | Sort-Object { try { [version]$_.Version } catch { [version]'0.0' } }, Date -Descending
              $sorted | Select-Object -Skip 1 | ForEach-Object {
                $dir = Split-Path $_.OriginalFileName
                $size = (Get-ChildItem -LiteralPath $dir -Recurse -File -Force -ErrorAction SilentlyContinue | Measure-Object Length -Sum).Sum
                $res += @{ p = "$($_.Driver)|$($_.ProviderName) $($_.ClassName) $($_.Version)"; s = [int64]$size }
              }
            }
            Out-Json $res
            """, elevated: true, timeoutSec: 300);
        var files = PowerShell.AsArray(r).Select(x => new CleanupFile(x.S("p"), x.L("s"))).OrderByDescending(f => f.Bytes).ToList();
        LastScan["oldDrivers"] = (files, new() { "DriverStore" });
        return new CleanupScan("oldDrivers", true, false, new() { "DriverStore" }, files.Sum(f => f.Bytes), files.Count, files.Take(200).ToList());
    }

    static async Task<CleanupResult> CleanOldDrivers()
    {
        if (!LastScan.TryGetValue("oldDrivers", out var s)) throw new MiguException("SCAN_FIRST", "Scan first.");
        var infs = s.Files.Select(f => f.Path.Split('|')[0]).Where(i => System.Text.RegularExpressions.Regex.IsMatch(i, @"^oem\d+\.inf$", RegexOptions.IgnoreCase)).ToList();
        var r = await PowerShell.RunJson($$"""
            $infs = @({{PowerShell.JsonArg(infs)}})
            $ok = @()
            foreach ($i in $infs) { & pnputil.exe /delete-driver $i | Out-Null; if ($LASTEXITCODE -eq 0) { $ok += $i } }
            Out-Json $ok
            """, elevated: true, timeoutSec: 900);
        var removed = PowerShell.AsArray(r).Select(x => x?.ToString() ?? "").ToHashSet(StringComparer.OrdinalIgnoreCase);
        var freed = s.Files.Where(f => removed.Contains(f.Path.Split('|')[0])).Sum(f => f.Bytes);
        LastScan.Remove("oldDrivers");
        return new CleanupResult("oldDrivers", freed, removed.Count, infs.Count - removed.Count);
    }

    public static async Task<List<CleanupScan>> Scan(IEnumerable<string> ids)
    {
        var outList = new List<CleanupScan>();
        foreach (var id in ids)
        {
            if (id == "recycleBin") { outList.Add(await ScanRecycleBin()); continue; }
            if (id == "doCache") { outList.Add(await ScanDeliveryOptimization()); continue; }
            if (id == "oldDrivers") { outList.Add(await ScanOldDrivers()); continue; }
            var cat = Cats.FirstOrDefault(c => c.Id == id);
            if (cat == null) continue;
            var (files, roots, partial) = await Task.Run(() =>
            {
                var roots = cat.Roots().Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                var files = new List<CleanupFile>();
                var partial = false;
                foreach (var r in roots) Walk(r, cat, files, ref partial);
                files.Sort((a, b) => b.Bytes.CompareTo(a.Bytes));
                return (files, roots, partial);
            });
            LastScan[id] = (files, roots);
            outList.Add(new CleanupScan(id, cat.Admin, partial, roots, files.Sum(f => f.Bytes), files.Count, files.Take(200).ToList()));
        }
        return outList;
    }

    static bool Inside(string file, IEnumerable<string> roots)
    {
        var f = Path.GetFullPath(file);
        return roots.Any(r => f.StartsWith(Path.TrimEndingDirectorySeparator(Path.GetFullPath(r)) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase));
    }

    static void RemoveEmptyDirs(string dir, bool keepRoot)
    {
        try
        {
            foreach (var d in new DirectoryInfo(dir).EnumerateDirectories())
                if (!d.Attributes.HasFlag(FileAttributes.ReparsePoint)) RemoveEmptyDirs(d.FullName, false);
            if (!keepRoot && !Directory.EnumerateFileSystemEntries(dir).Any()) Directory.Delete(dir);
        }
        catch { }
    }

    /// <summary>Deletes the files found by the last scan. The Recycle Bin is only emptied when it is in <paramref name="ids"/>.</summary>
    public static async Task<List<CleanupResult>> Clean(IEnumerable<string> ids)
    {
        var results = new List<CleanupResult>();
        foreach (var id in ids)
        {
            try
            {
                if (id == "recycleBin")
                {
                    var before = await ScanRecycleBin();
                    await PowerShell.RunJson("Clear-RecycleBin -Force -ErrorAction SilentlyContinue; Out-Json $true", timeoutSec: 300);
                    results.Add(new CleanupResult(id, before.Bytes, before.Files, 0));
                    continue;
                }
                if (id == "doCache")
                {
                    var before = await ScanDeliveryOptimization();
                    await PowerShell.RunJson("Delete-DeliveryOptimizationCache -Force; Out-Json $true", elevated: true, timeoutSec: 300);
                    results.Add(new CleanupResult(id, before.Bytes, 0, 0));
                    continue;
                }
                if (id == "oldDrivers") { results.Add(await CleanOldDrivers()); continue; }
                var cat = Cats.First(c => c.Id == id);
                if (!LastScan.TryGetValue(id, out var s)) throw new MiguException("SCAN_FIRST", "Scan first.");
                var files = s.Files.Where(f => Inside(f.Path, s.Roots)).ToList();
                long freed = 0; int deleted = 0, skipped = 0;
                if (cat.Admin)
                {
                    var r = await PowerShell.RunJson($$"""
                        $roots = @({{PowerShell.JsonArg(s.Roots)}})
                        $files = @({{PowerShell.JsonArg(files.Select(f => f.Path))}})
                        $stopWu = {{(id == "wuCache" ? "$true" : "$false")}}
                        if ($stopWu) { Stop-Service wuauserv -Force -ErrorAction SilentlyContinue; Stop-Service bits -Force -ErrorAction SilentlyContinue }
                        $freed = 0; $del = 0; $skip = 0
                        foreach ($f in $files) {
                          $ok = $false
                          foreach ($r in $roots) { if ($f.ToLower().StartsWith(($r.TrimEnd('\') + '\').ToLower())) { $ok = $true } }
                          if (-not $ok) { $skip++; continue }
                          try {
                            $it = Get-Item -LiteralPath $f -Force -ErrorAction Stop
                            if ($it.Attributes -band [IO.FileAttributes]::ReparsePoint) { $skip++; continue }
                            $len = $it.Length; Remove-Item -LiteralPath $f -Force -ErrorAction Stop; $freed += $len; $del++
                          } catch { $skip++ }
                        }
                        if ($stopWu) { Start-Service bits -ErrorAction SilentlyContinue; Start-Service wuauserv -ErrorAction SilentlyContinue }
                        Out-Json @{ freed = $freed; del = $del; skip = $skip }
                        """, elevated: true, timeoutSec: 900);
                    freed = r.L("freed"); deleted = (int)r.L("del"); skipped = (int)r.L("skip");
                }
                else
                {
                    await Task.Run(() =>
                    {
                        foreach (var f in files)
                        {
                            try
                            {
                                var fi = new FileInfo(f.Path);
                                if (!fi.Exists || fi.Attributes.HasFlag(FileAttributes.ReparsePoint)) { skipped++; continue; }
                                var len = fi.Length;
                                fi.Delete();
                                freed += len; deleted++;
                            }
                            catch { skipped++; }
                        }
                    });
                }
                if (cat.Filter == null) foreach (var r in s.Roots) RemoveEmptyDirs(r, true);
                LastScan.Remove(id);
                results.Add(new CleanupResult(id, freed, deleted, skipped));
            }
            catch (Exception e) { results.Add(new CleanupResult(id, 0, 0, 0, e.Message)); }
        }
        var total = results.Sum(r => r.FreedBytes);
        var mb = (total / 1048576.0).ToString("0.0", System.Globalization.CultureInfo.InvariantCulture);
        Log.Write(results.Any(r => r.Error != null) ? LogLevel.Warning : LogLevel.Success, "cleanup", $"Cleanup freed {mb} MB ({string.Join(", ", results.Select(r => r.Id))})",
            "log.cleanup", new() { ["mb"] = mb },
            string.Join("; ", results.Select(r => $"{r.Id}: {r.Deleted} deleted, {r.Skipped} skipped{(r.Error != null ? ", error: " + r.Error : "")}")));
        return results;
    }

    /// <summary>Long-running Windows component store cleanup (DISM).</summary>
    public static async Task ComponentCleanup()
    {
        await PowerShell.RunJson("$o = & dism.exe /Online /Cleanup-Image /StartComponentCleanup /NoRestart 2>&1; if ($LASTEXITCODE -ne 0) { throw ($o -join ' ') }; Out-Json $true", elevated: true, timeoutSec: 3600);
        Log.Write(LogLevel.Success, "cleanup", "Component store cleanup completed", "log.dismDone");
    }
}
