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
        _entries = (await Api.FetchDrivers()).OrderByDescending(e => e.ReleaseDate).ToList();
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
            using var res = await Http.GetAsync(e.Url, HttpCompletionOption.ResponseHeadersRead, ct);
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

    /// <summary>Launches the verified NVIDIA installer (interactive; it requests admin itself) and waits for it.</summary>
    public static async Task<DriverInstallResult> Install(string id)
    {
        var e = Find(id);
        var file = FileFor(e);
        if (!File.Exists(file) || !File.Exists(Marker(e))) throw new MiguException("NOT_DOWNLOADED", "Download and verify the driver first.");
        // Re-check the signature right before running, in case the file changed on disk.
        var (status, subject) = await Signature(file);
        if (status != "Valid" || !subject.Contains(e.Signer)) throw new MiguException("SIGNATURE", "The installer signature is no longer valid.");
        if (SettingsStore.Current.CreateRestorePoint) { try { await Tweaks.CreateRestorePoint(); } catch { } }
        var before = (await SystemInfo.Get(true)).Nvidia?.NvidiaDriver;
        Log.Write(LogLevel.Info, "driver_install", $"Started installer for {e.Name} {e.Version}", "log.driverInstallStart", new() { ["name"] = e.Name, ["version"] = e.Version });
        int code;
        try
        {
            using var proc = Process.Start(new ProcessStartInfo(file) { UseShellExecute = true })!;
            await proc.WaitForExitAsync();
            code = proc.ExitCode;
        }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new MiguException("ELEVATION_CANCELLED", "Administrator permission was declined."); }
        var after = (await SystemInfo.Get(true)).Nvidia?.NvidiaDriver;
        var ok = after == e.Version;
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
        try { File.Delete(FileFor(e)); File.Delete(Marker(e)); } catch { }
    }
}
