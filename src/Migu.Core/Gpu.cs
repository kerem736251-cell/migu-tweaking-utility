using System.Diagnostics;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace Migu.Core;

public sealed record NvidiaLive(string Name, string Driver, double MemoryTotalMb, double MaxGraphicsMhz, double MaxMemoryMhz,
    string PcieGen, string PcieWidth, double TemperatureC, double PowerLimitW, double PowerDrawW);

public sealed record NvSetting(uint Id, uint Value);

/// <summary>
/// NVIDIA support: live GPU data from nvidia-smi and driver profile (DRS) settings through NVIDIA Profile Inspector
/// (MIT licensed, downloaded from its official GitHub releases on first use and checked against the published digest).
/// </summary>
public static class Gpu
{
    static readonly string Smi = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "nvidia-smi.exe");
    static string NpiDir => Path.Combine(Paths.Tools, "npi");
    static readonly HttpClient Http = CreateHttp();
    static HttpClient CreateHttp()
    {
        var h = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        h.DefaultRequestHeaders.UserAgent.ParseAdd("MiguTweakingUtility");
        return h;
    }

    public static async Task<List<NvidiaLive>?> NvidiaSmi()
    {
        if (!File.Exists(Smi)) return null;
        const string fields = "name,driver_version,memory.total,clocks.max.graphics,clocks.max.memory,pcie.link.gen.max,pcie.link.width.current,temperature.gpu,power.limit,power.draw";
        try
        {
            var psi = new ProcessStartInfo(Smi, $"--query-gpu={fields} --format=csv,noheader,nounits") { RedirectStandardOutput = true, UseShellExecute = false, CreateNoWindow = true };
            using var p = Process.Start(psi)!;
            var outText = await p.StandardOutput.ReadToEndAsync();
            using var cts = new CancellationTokenSource(15_000);
            await p.WaitForExitAsync(cts.Token);
            if (p.ExitCode != 0) return null;
            static double N(string s) => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out var d) ? d : 0;
            return outText.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Select(line =>
            {
                var c = line.Split(',').Select(x => x.Trim()).ToArray();
                if (c.Length < 10) return null;
                return new NvidiaLive(c[0], c[1], N(c[2]), N(c[3]), N(c[4]), c[5], c[6], N(c[7]), N(c[8]), N(c[9]));
            }).Where(x => x != null).ToList()!;
        }
        catch { return null; }
    }

    // ------------------------------------------------------------------ NVIDIA Profile Inspector

    static string? FindNpiExe()
    {
        if (!Directory.Exists(NpiDir)) return null;
        return Directory.EnumerateFiles(NpiDir, "nvidiaProfileInspector.exe", SearchOption.AllDirectories).FirstOrDefault();
    }

    public static bool NpiInstalled => FindNpiExe() != null;

    public static async Task InstallNpi()
    {
        var cfg = Api.Catalog?.Tools?["npi"];
        var api = cfg?["releasesApi"]?.ToString() ?? "https://api.github.com/repos/Orbmu2k/nvidiaProfileInspector/releases/latest";
        var url = cfg?["url"]?.ToString();
        var expected = cfg?["sha256"]?.ToString()?.ToLowerInvariant();
        if (string.IsNullOrEmpty(url))
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, api);
            req.Headers.Accept.ParseAdd("application/vnd.github+json");
            var rel = JsonNode.Parse(await (await Http.SendAsync(req)).Content.ReadAsStringAsync());
            var asset = PowerShell.AsArray(rel?["assets"]).FirstOrDefault(a => a.S("name").EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
                ?? throw new MiguException("NPI_NOT_FOUND", "No downloadable NVIDIA Profile Inspector release found.");
            url = asset.S("browser_download_url");
            var digest = asset.S("digest");
            if (string.IsNullOrEmpty(expected) && digest.StartsWith("sha256:")) expected = digest[7..].ToLowerInvariant();
        }
        var bytes = await Http.GetByteArrayAsync(url);
        var hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        if (!string.IsNullOrEmpty(expected) && hash != expected) throw new MiguException("INTEGRITY", "NVIDIA Profile Inspector failed integrity verification.");
        var zip = Path.Combine(Paths.Tools, "npi.zip");
        await File.WriteAllBytesAsync(zip, bytes);
        if (Directory.Exists(NpiDir)) Directory.Delete(NpiDir, true);
        System.IO.Compression.ZipFile.ExtractToDirectory(zip, NpiDir);
        File.Delete(zip);
        if (FindNpiExe() == null) throw new MiguException("NPI_NOT_FOUND", "NVIDIA Profile Inspector was not found in the downloaded archive.");
        Log.Write(LogLevel.Success, "gpu", $"Installed NVIDIA Profile Inspector (sha256 {hash[..16]}...{(expected != null ? ", verified" : "")})", "log.npiInstalled");
    }

    /// <summary>Runs NPI through ShellExecute so Windows shows UAC itself when NPI requires admin.</summary>
    static async Task RunNpi(params string[] args)
    {
        var exe = FindNpiExe() ?? throw new MiguException("NPI_MISSING", "NVIDIA Profile Inspector is not installed.");
        var psi = new ProcessStartInfo(exe) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(exe)!, WindowStyle = ProcessWindowStyle.Hidden };
        foreach (var a in args) psi.ArgumentList.Add(a);
        Process p;
        try { p = Process.Start(psi)!; }
        catch (System.ComponentModel.Win32Exception ex) when (ex.NativeErrorCode == 1223) { throw new MiguException("ELEVATION_CANCELLED", "Administrator permission was declined."); }
        using var cts = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        await p.WaitForExitAsync(cts.Token);
    }

    sealed record NipSetting(uint Id, uint Value, string Raw);

    static string ReadNip(string file)
    {
        var b = File.ReadAllBytes(file);
        if (b.Length >= 2 && b[0] == 0xFF && b[1] == 0xFE) return Encoding.Unicode.GetString(b, 2, b.Length - 2);
        if (b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB) return Encoding.UTF8.GetString(b, 3, b.Length - 3);
        return Encoding.UTF8.GetString(b);
    }

    static Dictionary<uint, NipSetting> ParseBaseProfile(string xml)
    {
        var map = new Dictionary<uint, NipSetting>();
        var baseProfile = xml.Split("<Profile>").Skip(1).FirstOrDefault(p => Regex.IsMatch(p, @"<ProfileName>\s*Base Profile\s*</ProfileName>", RegexOptions.IgnoreCase));
        if (baseProfile == null) return map;
        foreach (Match m in Regex.Matches(baseProfile, @"<ProfileSetting>([\s\S]*?)</ProfileSetting>"))
        {
            string G(string tag) => Regex.Match(m.Groups[1].Value, $"<{tag}>([\\s\\S]*?)</{tag}>").Groups[1].Value.Trim();
            if (!uint.TryParse(G("SettingID"), out var id)) continue;
            uint.TryParse(G("SettingValue"), out var val);
            map[id] = new NipSetting(id, val, m.Value);
        }
        return map;
    }

    /// <summary>Exports all customized profiles, keeps a backup copy and returns the Base Profile settings.</summary>
    static async Task<Dictionary<uint, NipSetting>> ExportBase()
    {
        var exe = FindNpiExe() ?? throw new MiguException("NPI_MISSING", "NVIDIA Profile Inspector is not installed.");
        var dir = Path.GetDirectoryName(exe)!;
        var before = new HashSet<string>(Directory.GetFiles(dir), StringComparer.OrdinalIgnoreCase);
        await RunNpi("-exportCustomized");
        var created = Directory.GetFiles(dir, "*.nip").Where(f => !before.Contains(f)).OrderBy(f => f).ToList();
        if (created.Count == 0) throw new MiguException("NPI_EXPORT", "NVIDIA Profile Inspector did not export the driver profile.");
        var backup = Path.Combine(Paths.NvBackups, $"drs-{DateTime.UtcNow:yyyy-MM-ddTHH-mm-ss-fff}.nip");
        File.Move(created[^1], backup, true);
        foreach (var f in created.SkipLast(1)) try { File.Delete(f); } catch { }
        var map = ParseBaseProfile(ReadNip(backup));
        File.WriteAllText(Paths.NvState, JsonSerializer.Serialize(new { ts = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), values = map.ToDictionary(k => k.Key.ToString(), v => v.Value.Value) }));
        var all = Directory.GetFiles(Paths.NvBackups, "drs-*.nip").OrderBy(f => f).ToList();
        foreach (var f in all.Take(Math.Max(0, all.Count - 20))) try { File.Delete(f); } catch { }
        return map;
    }

    /// <summary>Last read Base Profile values, or null if never read.</summary>
    public static Dictionary<uint, uint>? CachedState()
    {
        try
        {
            var n = JsonNode.Parse(File.ReadAllText(Paths.NvState))!["values"]!.AsObject();
            return n.ToDictionary(kv => uint.Parse(kv.Key), kv => (uint)kv.Value!.GetValue<double>());
        }
        catch { return null; }
    }

    public static async Task<Dictionary<uint, uint>?> RefreshState()
    {
        if (!NpiInstalled) await InstallNpi();
        await ExportBase();
        Log.Write(LogLevel.Info, "gpu", "Read NVIDIA driver profile", "log.nvRead");
        return CachedState();
    }

    static string SettingXml(uint id, uint value) => $"""
              <ProfileSetting>
                <SettingNameInfo> </SettingNameInfo>
                <SettingID>{id}</SettingID>
                <SettingValue>{value}</SettingValue>
                <ValueType>Dword</ValueType>
              </ProfileSetting>
        """;

    static async Task ImportBase(Dictionary<uint, NipSetting> settings)
    {
        var xml = "<?xml version=\"1.0\" encoding=\"utf-16\"?>\n<ArrayOfProfile>\n  <Profile>\n    <ProfileName>Base Profile</ProfileName>\n    <Executeables />\n    <Settings>\n"
            + string.Join("\n", settings.Values.Select(s => s.Raw)) + "\n    </Settings>\n  </Profile>\n</ArrayOfProfile>";
        var file = Path.Combine(Paths.Work, $"migu-{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}.nip");
        File.WriteAllBytes(file, new byte[] { 0xFF, 0xFE }.Concat(Encoding.Unicode.GetBytes(xml)).ToArray());
        try { await RunNpi("-silentImport", file); } finally { try { File.Delete(file); } catch { } }
    }

    static async Task<List<NvSetting>> WriteSettings(IEnumerable<NvSetting> changes)
    {
        var list = changes.ToList();
        var current = await ExportBase();
        foreach (var c in list) current[c.Id] = new NipSetting(c.Id, c.Value, SettingXml(c.Id, c.Value));
        await ImportBase(current);
        var after = await ExportBase();
        return list.Where(c => !after.TryGetValue(c.Id, out var s) || s.Value != c.Value).ToList();
    }

    public static uint SettingId(JsonObject a) => (uint)(long)a["settingId"]!.GetValue<double>();
    public static uint Value(JsonObject a, string key = "value") => a[key] is { } v ? (uint)(long)v.GetValue<double>() : 0;

    /// <summary>Applies NVIDIA actions and returns each setting's previous value (null = was not customized).</summary>
    public static async Task<Dictionary<uint, uint?>> ApplySettings(IReadOnlyList<JsonObject> actions)
    {
        if (!NpiInstalled) await InstallNpi();
        var current = await ExportBase();
        var prev = new Dictionary<uint, uint?>();
        foreach (var a in actions) prev[SettingId(a)] = current.TryGetValue(SettingId(a), out var s) ? s.Value : null;
        var failed = await WriteSettings(actions.Select(a => new NvSetting(SettingId(a), Value(a))));
        // A value equal to the driver default may legitimately not appear as "customized".
        var real = failed.Where(f => actions.First(a => SettingId(a) == f.Id) is var a && Value(a, "defaultValue") != f.Value).ToList();
        if (real.Count > 0) throw new MiguException("NV_REJECTED", "Driver did not accept setting(s): " + string.Join(", ", real.Select(f => "0x" + f.Id.ToString("x"))));
        return prev;
    }

    public static async Task RestoreSettings(IEnumerable<NvSetting> items)
    {
        if (!NpiInstalled) await InstallNpi();
        await WriteSettings(items);
    }
}
