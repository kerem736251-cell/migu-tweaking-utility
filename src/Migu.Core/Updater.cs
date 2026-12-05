using System.Diagnostics;
using System.Security.Cryptography;

namespace Migu.Core;

public enum UpdateStatus { Idle, Checking, NotAvailable, Available, Downloading, Downloaded, Error }

public sealed record UpdateState(UpdateStatus Status, string? Version = null, int Percent = 0, string? Message = null, AppRelease? Release = null);

/// <summary>
/// Two update paths:
/// 1. Content updates (tweaks, presets, BIOS mappings, drivers, announcements) arrive as signed data from the backend
///    and are picked up by re-fetching the catalog; no reinstall needed.
/// 2. App updates: a signed release manifest names the installer URL and its SHA-256. The installer is downloaded,
///    hash-checked and then run; the app closes so the installer can replace it.
/// </summary>
public static class Updater
{
    static readonly HttpClient Http = CreateHttp();
    static HttpClient CreateHttp() { var h = new HttpClient { Timeout = Timeout.InfiniteTimeSpan }; h.DefaultRequestHeaders.UserAgent.ParseAdd("MiguTweakingUtility"); return h; }

    public static UpdateState State { get; private set; } = new(UpdateStatus.Idle);
    public static event Action<UpdateState>? Changed;
    static string? _installer;

    static void Emit(UpdateState s) { State = s; Changed?.Invoke(s); }

    public static bool IsNewer(string remote, string local)
    {
        static Version V(string s) => Version.TryParse(s.TrimStart('v').Split('-')[0], out var v) ? v : new Version(0, 0);
        return V(remote) > V(local);
    }

    public static async Task<UpdateState> Check()
    {
        Emit(new UpdateState(UpdateStatus.Checking));
        try
        {
            var rel = await Api.FetchLatestRelease();
            if (!IsNewer(rel.Version, AppConfig.FullVersion) || string.IsNullOrEmpty(rel.Url) || string.IsNullOrEmpty(rel.Sha256))
            {
                Emit(new UpdateState(UpdateStatus.NotAvailable));
                return State;
            }
            Emit(new UpdateState(UpdateStatus.Available, rel.Version, Release: rel));
            Log.Write(LogLevel.Info, "update", $"Update {rel.Version} available", "log.updateAvailable", new() { ["version"] = rel.Version });
            if (SettingsStore.Current.AutoDownloadUpdates) await Download();
        }
        catch (Exception e)
        {
            Emit(new UpdateState(UpdateStatus.Error, Message: e.Message));
            Log.Write(LogLevel.Warning, "update", "Update check failed", "log.updateFailed", details: e.Message);
        }
        return State;
    }

    public static async Task Download()
    {
        var rel = State.Release ?? throw new MiguException("NO_UPDATE", "No update available.");
        if (!rel.Url!.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) throw new MiguException("INSECURE", "Update URL must use HTTPS.");
        var file = Path.Combine(Paths.Updates, $"MiguTweakingUtility-Setup-{rel.Version}.exe");
        var tmp = file + ".part";
        try
        {
            using var res = await Http.GetAsync(rel.Url, HttpCompletionOption.ResponseHeadersRead);
            res.EnsureSuccessStatusCode();
            var total = res.Content.Headers.ContentLength ?? 0;
            using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using (var src = await res.Content.ReadAsStreamAsync())
            await using (var dst = File.Create(tmp))
            {
                var buf = new byte[1 << 16];
                long got = 0; int n, lastPct = -1;
                while ((n = await src.ReadAsync(buf)) > 0)
                {
                    sha.AppendData(buf, 0, n);
                    await dst.WriteAsync(buf.AsMemory(0, n));
                    got += n;
                    var pct = total > 0 ? (int)(got * 100 / total) : 0;
                    if (pct != lastPct) { lastPct = pct; Emit(State with { Status = UpdateStatus.Downloading, Percent = pct }); }
                }
            }
            var digest = Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
            if (digest != rel.Sha256!.ToLowerInvariant()) throw new MiguException("INTEGRITY", "The downloaded update failed integrity verification.");
            File.Move(tmp, file, true);
            _installer = file;
            Emit(State with { Status = UpdateStatus.Downloaded, Percent = 100 });
            Log.Write(LogLevel.Success, "update", $"Update {rel.Version} downloaded and verified", "log.updateDownloaded", new() { ["version"] = rel.Version });
        }
        catch (Exception e)
        {
            try { File.Delete(tmp); } catch { }
            Emit(new UpdateState(UpdateStatus.Error, rel.Version, Message: e.Message, Release: rel));
            Log.Write(LogLevel.Warning, "update", "Update download failed", "log.updateFailed", details: e.Message);
        }
    }

    /// <summary>Starts the verified installer silently; the caller must then exit the app.</summary>
    public static void Install()
    {
        if (_installer == null || !File.Exists(_installer)) throw new MiguException("NOT_DOWNLOADED", "Download the update first.");
        Log.Write(LogLevel.Info, "update", "Installing update and restarting", "log.updateInstalling");
        Process.Start(new ProcessStartInfo(_installer, "/SILENT /SUPPRESSMSGBOXES /NORESTART /RESTARTAPPLICATIONS") { UseShellExecute = true });
    }
}
