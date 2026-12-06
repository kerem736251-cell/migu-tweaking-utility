using System.Diagnostics;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Migu.Core;

public sealed record DriverInstall(string Version, long Ts, string? From);
public sealed record DriverRow(DriverEntry Entry, bool Installed, bool Downloaded);
public sealed record DriverList(string? Current, List<DriverInstall> History, List<DriverRow> Drivers);
public sealed record DriverInstallResult(bool Ok, int ExitCode, string? Active, bool RestartLikely);

/// <summary>
/// NVIDIA driver library. Entries come from the signed server catalog (filtered by tier on the server). Every download is
/// checked against its published SHA-256 (when given) and its Authenticode signature must be valid and issued to the
/// expected signer before the installer may run. Only official, signed NVIDIA installers are listed.
/// </summary>
public static class Drivers
{
    static readonly HttpClient Http = CreateHttp();
    static HttpClient CreateHttp() { var h = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; h.DefaultRequestHeaders.UserAgent.ParseAdd("MiguTweakingUtility"); return h; }

    static string HistFile => Path.Combine(Paths.Drivers, "history.json");
    static List<DriverInstall> ReadHist() { try { return JsonSerializer.Deserialize<List<DriverInstall>>(File.ReadAllText(HistFile), Json.Options) ?? new(); } catch { return new(); } }

    static List<DriverEntry> _entries = new();
    static string FileFor(DriverEntry e) => Path.Combine(Paths.Drivers, $"{Regex.Replace(e.Id, "[^a-zA-Z0-9_.-]", "_")}-{e.Version}.exe");
    static string Marker(DriverEntry e) => FileFor(e) + ".verified";
    static DriverEntry Find(string id) => _entries.FirstOrDefault(x => x.Id == id) ?? throw new MiguException("UNKNOWN", "Unknown driver.");

    public static async Task<DriverList> List()
    {
        Api.RequireFeature(f => f.DriverLibrary);
        var catalog = await Api.FetchDrivers();
        var online = await OnlineVersions(catalog.FirstOrDefault()?.Tier ?? Tier.Member);
        _entries = catalog.Concat(online.Where(o => catalog.All(c => c.Version != o.Version)))
            .OrderByDescending(e => Ver(e.Version)).ToList();
        var current = (await SystemInfo.Get()).Nvidia?.NvidiaDriver;
        return new DriverList(current, ReadHist(), _entries.Select(e => new DriverRow(e, current == e.Version, File.Exists(FileFor(e)) && File.Exists(Marker(e)))).ToList());
    }

    static async Task<(string Status, string Subject)> Signature(string file)
    {
        var r = await PowerShell.RunJson($"$s = Get-AuthenticodeSignature -LiteralPath {PowerShell.Str(file)}; Out-Json @{{ status = $s.Status.ToString(); subject = [string]$s.SignerCertificate.Subject }}");
        return (r.S("status"), r.S("subject"));
    }

    public static async Task Download(string id, IProgress<(long Got, long Total)>? progress, CancellationToken ct)
    {
        var e = Find(id);
        if (!e.Url.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new MiguException("INSECURE", "Driver URL must use HTTPS.");
        var file = FileFor(e);
        var tmp = file + ".part";
        var p = new Dictionary<string, string> { ["name"] = e.Name, ["version"] = e.Version };
        Log.Write(LogLevel.Info, "driver_download", $"Downloading driver {e.Name} {e.Version}", "log.driverDownloadStart", p);
        try
        {
            var res = await Http.GetAsync(e.Url, HttpCompletionOption.ResponseHeadersRead, ct);
            // Versions from NVIDIA's search can be Studio drivers, which use a different file name.
            if (res.StatusCode == System.Net.HttpStatusCode.NotFound && e.Url == GameReadyUrl(e.Version))
            {
                res.Dispose();
                res = await Http.GetAsync(StudioUrl(e.Version), HttpCompletionOption.ResponseHeadersRead, ct);
            }
            using var _res = res;
            if (!res.IsSuccessStatusCode) throw new MiguException("DOWNLOAD", $"Download failed ({(int)res.StatusCode}).");
            var total = res.Content.Headers.ContentLength ?? e.SizeBytes ?? 0;
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var src = await res.Content.ReadAsStreamAsync(ct))
            await using (var dst = File.Create(tmp))
            {
                var buf = new byte[1 << 16];
                long got = 0; var last = Stopwatch.StartNew();
                int n;
                while ((n = await src.ReadAsync(buf, ct)) > 0)
                {
                    sha.AppendData(buf, 0, n);
                    await dst.WriteAsync(buf.AsMemory(0, n), ct);
                    got += n;
                    if (last.ElapsedMilliseconds > 250) { last.Restart(); progress?.Report((got, total)); }
                }
                progress?.Report((got, got));
            }
            var digest = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
            if (!string.IsNullOrEmpty(e.Sha256) && digest != e.Sha256.ToLowerInvariant()) throw new MiguException("INTEGRITY", "SHA-256 mismatch: the file is not the published driver.");
            File.Move(tmp, file, true);
            var (status, subject) = await Signature(file);
            if (status != "Valid" || !subject.Contains(e.Signer))
            {
                File.Delete(file);
                throw new MiguException("SIGNATURE", $"Signature check failed ({status}, {(string.IsNullOrEmpty(subject) ? "unsigned" : subject)}).");
            }
            File.WriteAllText(Marker(e), JsonSerializer.Serialize(new { sha256 = digest, signer = subject, ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() }));
            Log.Write(LogLevel.Success, "driver_download", $"Downloaded and verified {e.Name} {e.Version}", "log.driverDownloaded", p, $"sha256 {digest}; signer {subject}");
        }
        catch (Exception ex)
        {
            try { File.Delete(tmp); } catch { }
            Log.Write(LogLevel.Error, "driver_download", $"Driver download failed: {e.Name} {e.Version}", "log.driverDownloadFailed", p, ex is OperationCanceledException ? "cancelled" : ex.Message);
            throw;
        }
    }

<<<<<<< Updated upstream

    // ------------------------------------------------------------------ online version list

    static double Ver(string v) => double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var d) ? d : 0;
    static string GameReadyUrl(string v) => $"https://us.download.nvidia.com/Windows/{v}/{v}-desktop-win10-win11-64bit-international-dch-whql.exe";
    static string StudioUrl(string v) => $"https://us.download.nvidia.com/Windows/{v}/{v}-desktop-win10-win11-64bit-international-nsd-dch-whql.exe";
    static List<DriverEntry>? _online;
    static DateTime _onlineAt;

    /// <summary>
    /// Recent WHQL desktop drivers straight from NVIDIA's driver search (GeForce RTX 50/40/30/20 and GTX 16 share one
    /// package). Best effort: when NVIDIA cannot be reached, only the catalog entries are shown. Every download is still
    /// checked for a valid NVIDIA Authenticode signature before anything runs.
    /// </summary>
    static async Task<List<DriverEntry>> OnlineVersions(Tier tier)
    {
        if (_online != null && DateTime.UtcNow - _onlineAt < TimeSpan.FromHours(6)) return _online;
        var found = new Dictionary<string, string>();
        foreach (var psid in new[] { 131, 129, 127, 120 })
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(12));
                var html = await Http.GetStringAsync($"https://www.nvidia.com/Download/processFind.aspx?psid={psid}&osid=57&lid=1&whql=1&lang=en-us&ctk=0&dtcid=1", cts.Token);
                foreach (Match m in Regex.Matches(html, @">\s*(\d{3}\.\d{2})\s*</td>\s*<td[^>]*>\s*([A-Za-z]+\s+\d{1,2},\s+\d{4})"))
                    found.TryAdd(m.Groups[1].Value, DateTime.TryParse(m.Groups[2].Value, System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d) ? d.ToString("yyyy-MM-dd") : "");
                if (found.Count == 0)
                    foreach (Match m in Regex.Matches(html, @">\s*(5\d\d\.\d{2}|6\d\d\.\d{2})\s*<")) found.TryAdd(m.Groups[1].Value, "");
            }
            catch (Exception ex) { Log.Write(LogLevel.Warning, "driver_list", "NVIDIA driver search not reachable", null, null, ex.Message); }
            if (found.Count >= 10) break;
        }
        _online = found.OrderByDescending(kv => Ver(kv.Key)).Take(15).Select(kv => new DriverEntry
        {
            Id = "nv-" + kv.Key, Name = "NVIDIA Game Ready Driver", Version = kv.Key, ReleaseDate = kv.Value, Kind = "official", Tier = tier,
            SupportedGpus = "GeForce RTX 50/40/30/20, GTX 16 (desktop)", SupportedWindows = "Windows 10 / 11 64-bit",
            Description = new Localized { En = "Official NVIDIA driver, installed clean: telemetry, GeForce Experience / NVIDIA App and other extras are removed before the installer starts.", De = "Offizieller NVIDIA-Treiber, sauber installiert: Telemetrie, GeForce Experience / NVIDIA App und andere Extras werden entfernt, bevor der Installer startet." },
            Changelog = new Localized { En = $"See NVIDIA's release notes for {kv.Key}.", De = $"Siehe NVIDIAs Versionshinweise zu {kv.Key}." },
            Url = GameReadyUrl(kv.Key), Signer = "NVIDIA Corporation",
        }).ToList();
        _onlineAt = DateTime.UtcNow;
        return _online;
    }

    // ------------------------------------------------------------------ clean install (NVCleanstall-style)

    /// <summary>Components kept from the NVIDIA package. Everything else (GeForce Experience, NVIDIA App, telemetry, ShadowPlay, FrameView, USB-C driver, update core …) is dropped.</summary>
    static readonly string[] Keep = { "Display.Driver", "Display.Optimus", "NVI2", "PhysX", "HDAudio", "EULA.txt", "ListDevices.txt", "setup.cfg", "setup.exe", "license.txt" };

    static string CleanDir(DriverEntry e) => Path.Combine(Paths.Drivers, $"{Regex.Replace(e.Id, "[^a-zA-Z0-9_.-]", "_")}-{e.Version}-clean");
    static string CleanMarker(DriverEntry e) => Path.Combine(CleanDir(e), ".migu-clean");
    public static bool IsPrepared(string id) => _entries.FirstOrDefault(x => x.Id == id) is { } e && File.Exists(CleanMarker(e));

    /// <summary>7-Zip: an installed 7z.exe, else the official 7zr.exe from 7-zip.org (downloaded once into the tools folder).</summary>
    static async Task<(string Exe, bool Full)> SevenZip(CancellationToken ct)
    {
        foreach (var pf in new[] { Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86) })
        {
            var full = Path.Combine(pf, "7-Zip", "7z.exe");
            if (File.Exists(full)) return (full, true);
        }
        var r = Path.Combine(Paths.Tools, "7zr.exe");
        if (!File.Exists(r))
        {
            var bytes = await Http.GetByteArrayAsync("https://www.7-zip.org/a/7zr.exe", ct);
            if (bytes.Length < 100_000 || bytes[0] != (byte)'M' || bytes[1] != (byte)'Z') throw new MiguException("TOOL", "7-Zip could not be downloaded.");
            await File.WriteAllBytesAsync(r, bytes, ct);
        }
        return (r, false);
    }

    /// <summary>The NVIDIA package is a 7z self-extractor. 7zr.exe only reads plain .7z, so the archive is cut out of the .exe first.</summary>
    static async Task<string> CarveArchive(string exe, string dest, CancellationToken ct)
    {
        byte[] sig = { (byte)'7', (byte)'z', 0xBC, 0xAF, 0x27, 0x1C };
        await using var src = File.OpenRead(exe);
        var buf = new byte[1 << 20];
        long offset = -1, pos = 0;
        while (offset < 0 && pos < Math.Min(src.Length, 64L << 20))
        {
            src.Position = pos;
            var n = await src.ReadAsync(buf, ct);
            if (n < sig.Length) break;
            for (var i = 0; i <= n - sig.Length; i++)
                if (buf.AsSpan(i, sig.Length).SequenceEqual(sig)) { offset = pos + i; break; }
            pos += n - sig.Length;
        }
        if (offset < 0) throw new MiguException("EXTRACT", "The NVIDIA package has an unexpected format.");
        src.Position = offset;
        await using var dst = File.Create(dest);
        await src.CopyToAsync(dst, ct);
        return dest;
    }

    static async Task Run7z(string exe, string args, CancellationToken ct)
    {
        using var p = Process.Start(new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true })!;
        var err = p.StandardError.ReadToEndAsync(ct);
        _ = p.StandardOutput.ReadToEndAsync(ct);
        await p.WaitForExitAsync(ct);
        if (p.ExitCode != 0) throw new MiguException("EXTRACT", $"Extracting the driver failed ({p.ExitCode}): {(await err).Trim()}");
    }

    /// <summary>Download (if needed), extract and strip the package in the background. Returns the path of the slim setup.exe.</summary>
    public static async Task<string> PrepareClean(string id, IProgress<string>? stage, IProgress<(long Got, long Total)>? progress, CancellationToken ct)
    {
        var e = Find(id);
        if (!File.Exists(FileFor(e)) || !File.Exists(Marker(e))) { stage?.Report("download"); await Download(id, progress, ct); }
        var dir = CleanDir(e);
        var setup = Path.Combine(dir, "setup.exe");
        if (File.Exists(CleanMarker(e)) && File.Exists(setup)) return setup;
        var p = new Dictionary<string, string> { ["version"] = e.Version };
        try
        {
            stage?.Report("extract");
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
            Directory.CreateDirectory(dir);
            var (sz, full) = await SevenZip(ct);
            if (full) await Run7z(sz, $"x -y -o\"{dir}\" \"{FileFor(e)}\"", ct);
            else
            {
                var archive = await CarveArchive(FileFor(e), Path.Combine(Paths.Work, $"nv-{e.Version}.7z"), ct);
                try { await Run7z(sz, $"x -y -o\"{dir}\" \"{archive}\"", ct); } finally { try { File.Delete(archive); } catch { } }
            }
            if (!File.Exists(setup)) throw new MiguException("EXTRACT", "setup.exe is missing from the NVIDIA package.");

            stage?.Report("debloat");
            var removed = new List<string>();
            foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
            {
                var name = Path.GetFileName(entry);
                if (Keep.Contains(name, StringComparer.OrdinalIgnoreCase)) continue;
                if (Directory.Exists(entry)) Directory.Delete(entry, true); else File.Delete(entry);
                removed.Add(name);
            }
            // The removed GeForce Experience / NVIDIA App folder holds the EULA and privacy files setup.cfg points to.
            var cfg = Path.Combine(dir, "setup.cfg");
            if (File.Exists(cfg))
                File.WriteAllLines(cfg, File.ReadAllLines(cfg).Where(l => !Regex.IsMatch(l, @"\$\{\{(EulaHtmlFile|FunctionalConsentFile|PrivacyPolicyFile)\}\}")));

            var (status, subject) = await Signature(setup);
            if (status != "Valid" || !subject.Contains(e.Signer)) throw new MiguException("SIGNATURE", "The extracted NVIDIA setup is not validly signed.");
            File.WriteAllText(CleanMarker(e), string.Join("\n", removed));
            Log.Write(LogLevel.Success, "driver_clean", $"Prepared clean driver {e.Version}", "log.driverPrepared", p, "removed: " + string.Join(", ", removed));
            return setup;
        }
        catch (Exception ex)
        {
            try { Directory.Delete(dir, true); } catch { }
            Log.Write(LogLevel.Error, "driver_clean", $"Preparing clean driver {e.Version} failed", "log.driverPrepareFailed", p, ex is OperationCanceledException ? "cancelled" : ex.Message);
            throw;
        }
    }

    /// <summary>Launches the verified NVIDIA installer (interactive; it requests admin itself) and waits for it.</summary>
    public static async Task<DriverInstallResult> Install(string id)
    {
        var e = Find(id);
        if (!File.Exists(CleanMarker(e))) throw new MiguException("NOT_DOWNLOADED", "Prepare the clean driver first.");
=======
    // ------------------------------------------------------------------ clean install (NVCleanstall-style)

    /// <summary>7-Zip console extractor (LGPL), fetched from the official 7-Zip GitHub release and pinned by SHA-256.</summary>
    const string SevenZipUrl = "https://github.com/ip7z/7zip/releases/download/26.06/7zr.exe";
    const string SevenZipSha256 = "e80db2dad715a6c5adabe292d31ed54e11f4e9b99ca349827b50573b175891bc";
    static string SevenZip => Path.Combine(Paths.Tools, "7zr.exe");

    /// <summary>What stays in the package: the display driver, its installer core, HDMI/DP audio and PhysX. Everything else
    /// (NVIDIA App, GeForce Experience, telemetry, ShadowPlay, FrameView, USB-C driver, ...) is removed.</summary>
    static readonly HashSet<string> Keep = new(StringComparer.OrdinalIgnoreCase)
        { "Display.Driver", "NVI2", "HDAudio", "PhysX", "EULA.txt", "license.txt", "ListDevices.txt", "setup.cfg", "setup.exe" };
    /// <summary>setup.cfg lines that point at files from removed components; the installer refuses to start while they remain.</summary>
    static readonly string[] CfgDrop = { "${{EulaHtmlFile}}", "${{FunctionalConsentFile}}", "${{PrivacyPolicyFile}}" };

    static string CleanDir(DriverEntry e) => FileFor(e) + ".clean";
    static string CleanMarker(DriverEntry e) => Path.Combine(CleanDir(e), ".migu-clean");

    static string Sha256Of(string file) { using var s = File.OpenRead(file); return Convert.ToHexString(SHA256.HashData(s)).ToLowerInvariant(); }

    static async Task EnsureSevenZip(CancellationToken ct)
    {
        if (File.Exists(SevenZip) && Sha256Of(SevenZip) == SevenZipSha256) return;
        var tmp = SevenZip + ".part";
        var bytes = await Http.GetByteArrayAsync(SevenZipUrl, ct);
        if (Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant() != SevenZipSha256) throw new MiguException("INTEGRITY", "The extractor (7zr.exe) did not match its published hash.");
        await File.WriteAllBytesAsync(tmp, bytes, ct);
        File.Move(tmp, SevenZip, true);
    }

    static async Task<(int Code, string Err)> Hidden(string exe, string args, CancellationToken ct)
    {
        var psi = new ProcessStartInfo(exe, args) { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true, WindowStyle = ProcessWindowStyle.Hidden };
        using var p = Process.Start(psi)!;
        var outTask = p.StandardOutput.ReadToEndAsync(ct);
        var errTask = p.StandardError.ReadToEndAsync(ct);
        try { await p.WaitForExitAsync(ct); }
        catch (OperationCanceledException) { try { p.Kill(true); } catch { } throw; }
        await outTask;
        return (p.ExitCode, (await errTask).Trim());
    }

    /// <summary>
    /// Builds a debloated copy of the downloaded package, invisibly: extracts it, removes every component except the driver,
    /// HD audio and PhysX, and fixes setup.cfg. The NVIDIA setup itself is only shown later by <see cref="Install"/>.
    /// </summary>
    public static async Task Prepare(string id, CancellationToken ct)
    {
        var e = Find(id);
        var pkg = FileFor(e);
        if (!File.Exists(pkg) || !File.Exists(Marker(e))) throw new MiguException("NOT_DOWNLOADED", "Download and verify the driver first.");
        if (File.Exists(CleanMarker(e)) && File.Exists(Path.Combine(CleanDir(e), "setup.exe"))) return;
        var (status, subject) = await Signature(pkg);
        if (status != "Valid" || !subject.Contains(e.Signer)) throw new MiguException("SIGNATURE", "The driver package signature is no longer valid.");
        var p = new Dictionary<string, string> { ["name"] = e.Name, ["version"] = e.Version };
        await EnsureSevenZip(ct);
        var dir = CleanDir(e);
        try { if (Directory.Exists(dir)) Directory.Delete(dir, true); } catch { }
        var (code, err) = await Hidden(SevenZip, $"x -y -bso0 -bsp0 \"-o{dir}\" \"{pkg}\"", ct);
        if (code != 0 || !File.Exists(Path.Combine(dir, "setup.exe")))
        {
            try { Directory.Delete(dir, true); } catch { }
            throw new MiguException("EXTRACT", $"Could not unpack the driver package (7-Zip exit {code}). {err}".Trim());
        }
        var removed = new List<string>();
        foreach (var entry in Directory.EnumerateFileSystemEntries(dir))
        {
            var name = Path.GetFileName(entry);
            if (Keep.Contains(name)) continue;
            if (Directory.Exists(entry)) Directory.Delete(entry, true); else File.Delete(entry);
            removed.Add(name);
        }
        var cfg = Path.Combine(dir, "setup.cfg");
        if (File.Exists(cfg)) File.WriteAllLines(cfg, File.ReadAllLines(cfg).Where(l => !CfgDrop.Any(d => l.Contains(d, StringComparison.OrdinalIgnoreCase))));
        var (st2, sub2) = await Signature(Path.Combine(dir, "setup.exe"));
        if (st2 != "Valid" || !sub2.Contains(e.Signer)) { try { Directory.Delete(dir, true); } catch { } throw new MiguException("SIGNATURE", "The unpacked NVIDIA setup is not signed by NVIDIA."); }
        File.WriteAllText(CleanMarker(e), string.Join("\n", removed));
        Log.Write(LogLevel.Success, "driver_clean", $"Prepared clean install of {e.Name} {e.Version}", "log.driverCleaned", p, "removed: " + string.Join(", ", removed));
    }

    /// <summary>Launches the debloated NVIDIA setup as a clean install (interactive; it requests admin itself) and waits for it.</summary>
    public static async Task<DriverInstallResult> Install(string id)
    {
        var e = Find(id);
        await Prepare(id, CancellationToken.None);
>>>>>>> Stashed changes
        var file = Path.Combine(CleanDir(e), "setup.exe");
        // Re-check the signature right before running, in case the file changed on disk.
        var (status, subject) = await Signature(file);
        if (status != "Valid" || !subject.Contains(e.Signer)) throw new MiguException("SIGNATURE", "The installer signature is no longer valid.");
        if (SettingsStore.Current.CreateRestorePoint) { try { await Tweaks.CreateRestorePoint(); } catch { } }
        var before = (await SystemInfo.Get(true)).Nvidia?.NvidiaDriver;
        Log.Write(LogLevel.Info, "driver_install", $"Started installer for {e.Name} {e.Version}", "log.driverInstallStart", new() { ["name"] = e.Name, ["version"] = e.Version });
        int code;
        try
        {
<<<<<<< Updated upstream
            // Clean install: the NVIDIA setup shows only its progress window (no EULA, no options, no finish page).
            using var proc = Process.Start(new ProcessStartInfo(file, "-clean -passive -noeula -nofinish -noreboot") { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(file)! })!;
=======
            using var proc = Process.Start(new ProcessStartInfo(file, "-clean") { UseShellExecute = true, WorkingDirectory = CleanDir(e) })!;
>>>>>>> Stashed changes
            await proc.WaitForExitAsync();
            code = proc.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new MiguException("ELEVATION_CANCELLED", "Administrator permission was declined."); }
        var after = (await SystemInfo.Get(true)).Nvidia?.NvidiaDriver;
        var ok = after == e.Version;
        if (ok) { try { Directory.Delete(CleanDir(e), true); } catch { } }
        if (ok)
        {
            var h = ReadHist();
            h.Insert(0, new DriverInstall(e.Version, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), before));
            File.WriteAllText(HistFile, JsonSerializer.Serialize(h, Json.Options));
        }
        Log.Write(ok ? LogLevel.Success : LogLevel.Warning, "driver_install",
            ok ? $"Installed driver {e.Version}" : $"Installer finished (exit {code}); active driver is {after ?? "unknown"}",
            ok ? "log.driverInstalled" : "log.driverInstallUnconfirmed", new() { ["version"] = e.Version, ["code"] = code.ToString(), ["active"] = after ?? "?" });
        return new DriverInstallResult(ok, code, after, !ok && code == 0);
    }

    public static void DeleteDownload(string id)
    {
        var e = _entries.FirstOrDefault(x => x.Id == id);
        if (e == null) return;
<<<<<<< Updated upstream
        try { File.Delete(FileFor(e)); File.Delete(Marker(e)); } catch { }
        try { if (Directory.Exists(CleanDir(e))) Directory.Delete(CleanDir(e), true); } catch { }
=======
        try { File.Delete(FileFor(e)); File.Delete(Marker(e)); if (Directory.Exists(CleanDir(e))) Directory.Delete(CleanDir(e), true); } catch { }
>>>>>>> Stashed changes
    }
}
