using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Migu.Core;

public sealed record BiosOption(string Value, string Label, bool Current);
public sealed record BiosSetting(int Index, string Question, string Help, string Token, string Offset, string Width, string BiosDefault, List<BiosOption> Options, string? Numeric);
public sealed record BiosDump(string File, DateTime ReadAt, List<BiosSetting> Settings, string Header, string Crc);
public sealed record BiosBackup(string File, DateTime Ts, bool Original);
public sealed record ScewinStatus(bool Configured, string? Dir, List<string> Drivers, List<BiosBackup> Backups);
public sealed record BiosChange(int Index, string? Option = null, string? Numeric = null);
public sealed record BiosChangeResult(int Index, string Question, bool Ok);
public sealed record BiosApplyResult(bool Ok, List<BiosChangeResult> Results, BiosDump? Dump, string Output);

/// <summary>
/// BIOS settings through AMI SCEWIN (SCE for Windows). SCEWIN is proprietary AMI software, so the user points the app
/// at their own copy (SCEWIN_64.exe plus its driver files). The app exports the BIOS setup variables, writes only the
/// settings the user changes and verifies them by exporting again. The first export is kept as the original backup.
/// </summary>
public static class Bios
{
    static readonly Encoding Latin1 = Encoding.Latin1;
    static string CfgFile => Path.Combine(Paths.Bios, "config.json");
    sealed class Cfg { public string? ScewinDir { get; set; } }
    static Cfg GetCfg() { try { return JsonSerializer.Deserialize<Cfg>(File.ReadAllText(CfgFile), Json.Options) ?? new(); } catch { return new(); } }

    public static ScewinStatus Status()
    {
        var dir = GetCfg().ScewinDir;
        var ok = dir != null && File.Exists(Path.Combine(dir, "SCEWIN_64.exe"));
        var drivers = ok ? new[] { "amifldrv64.sys", "amigendrv64.sys" }.Where(d => File.Exists(Path.Combine(dir!, d))).ToList() : new List<string>();
        return new ScewinStatus(ok, ok ? dir : null, drivers, ListBackups());
    }

    /// <summary>Sets the SCEWIN location from the path the user picked.</summary>
    public static ScewinStatus SetScewin(string exePath)
    {
        if (!Path.GetFileName(exePath).Equals("SCEWIN_64.exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(exePath))
            throw new MiguException("BAD_FILE", "Please select SCEWIN_64.exe.");
        var dir = Path.GetDirectoryName(exePath)!;
        File.WriteAllText(CfgFile, JsonSerializer.Serialize(new Cfg { ScewinDir = dir }, Json.Options));
        Log.Write(LogLevel.Info, "bios", $"SCEWIN location set to {dir}", "log.scewinSet");
        return Status();
    }

    public static List<BiosBackup> ListBackups() =>
        Directory.GetFiles(Paths.Bios, "nvram-*.txt").Select(f => new BiosBackup(Path.GetFileName(f), File.GetLastWriteTime(f), f.Contains("-original")))
            .OrderByDescending(b => b.File, StringComparer.Ordinal).ToList();

    // ------------------------------------------------------------------ parsing

    static readonly Regex QuestionStart = new(@"^\s*Setup Question\s*=", RegexOptions.Compiled);

    static (string Header, List<string> Blocks) Parse(string text)
    {
        var lines = text.Replace("\r\n", "\n").Split('\n');
        var first = Array.FindIndex(lines, l => QuestionStart.IsMatch(l));
        var header = string.Join("\n", first < 0 ? lines : lines[..first]);
        var blocks = new List<string>();
        var cur = new List<string>();
        if (first >= 0)
            foreach (var l in lines[first..])
            {
                if (QuestionStart.IsMatch(l) && cur.Count > 0) { blocks.Add(string.Join("\n", cur)); cur.Clear(); }
                cur.Add(l);
            }
        if (cur.Count > 0) blocks.Add(string.Join("\n", cur));
        return (header, blocks);
    }

    static string Field(string block, string name) => Regex.Match(block, $@"^\s*{name}\s*=\s*(.*?)\s*(//.*)?$", RegexOptions.Multiline).Groups[1].Value.Trim();

    static BiosSetting ParseBlock(string block, int index)
    {
        var options = new List<BiosOption>();
        var lines = block.Split('\n');
        var optStart = Array.FindIndex(lines, l => Regex.IsMatch(l, @"^\s*Options\s*="));
        if (optStart >= 0)
            for (var i = optStart; i < lines.Length; i++)
            {
                var line = i == optStart ? Regex.Replace(lines[i], @"^\s*Options\s*=", "") : lines[i];
                var m = Regex.Match(line, @"^\s*(\*?)\[([0-9A-Fa-f]+)\]\s*(.*?)\s*(//.*)?$");
                if (!m.Success) { if (i > optStart) break; continue; }
                options.Add(new BiosOption(m.Groups[2].Value, m.Groups[3].Value, m.Groups[1].Value == "*"));
            }
        var val = Regex.Match(block, @"^\s*Value\s*=\s*<([^>]*)>", RegexOptions.Multiline);
        return new BiosSetting(index, Field(block, "Setup Question"), Field(block, "Help String"), Field(block, "Token"), Field(block, "Offset"),
            Field(block, "Width"), Field(block, "BIOS Default"), options, val.Success ? val.Groups[1].Value : null);
    }

    static (BiosDump Dump, List<string> Blocks)? _last;

    static BiosDump LoadDump(string file)
    {
        var (header, blocks) = Parse(File.ReadAllText(file, Latin1));
        var settings = blocks.Select(ParseBlock).Where(s => s.Question.Length > 0).ToList();
        var crc = Regex.Match(header, @"HIICrc32\s*=\s*(\S+)", RegexOptions.IgnoreCase).Groups[1].Value;
        var dump = new BiosDump(Path.GetFileName(file), File.GetLastWriteTime(file), settings, header, crc);
        _last = (dump, blocks);
        return dump;
    }

    // ------------------------------------------------------------------ SCEWIN runs

    static string Script(string steps)
    {
        var dir = GetCfg().ScewinDir;
        if (dir == null || !File.Exists(Path.Combine(dir, "SCEWIN_64.exe"))) throw new MiguException("NO_SCEWIN", "SCEWIN is not configured.");
        return $$"""
            Set-Location -LiteralPath {{PowerShell.Str(dir)}}
            function Run-Sce([string[]]$a) { $o = & .\SCEWIN_64.exe @a 2>&1 | Out-String; return @{ code = $LASTEXITCODE; out = $o } }
            {{steps}}
            """;
    }

    static string Stamp() => DateTime.UtcNow.ToString("yyyy-MM-ddTHH-mm-ss-fff");

    public static async Task<BiosDump> Read()
    {
        Api.RequireFeature(f => f.Bios);
        var hasOriginal = ListBackups().Any(b => b.Original);
        var file = Path.Combine(Paths.Bios, $"nvram-{Stamp()}{(hasOriginal ? "" : "-original")}.txt");
        var r = await PowerShell.RunJson(Script($"$r = Run-Sce @('/o', '/s', {PowerShell.Str(file)})\nOut-Json $r"), elevated: true, timeoutSec: 180);
        if (!File.Exists(file) || new FileInfo(file).Length < 100)
        {
            var o = r.S("out").Trim();
            Log.Write(LogLevel.Error, "bios", "SCEWIN could not export BIOS settings", "log.biosReadFailed", details: o);
            throw new MiguException("SCEWIN_READ", "SCEWIN could not read this BIOS. " + string.Join(" ", o.Split('\n').TakeLast(3)));
        }
        var dump = LoadDump(file);
        // Keep the original export plus the 15 newest.
        foreach (var b in ListBackups().Where(b => !b.Original).Skip(15)) try { File.Delete(Path.Combine(Paths.Bios, b.File)); } catch { }
        Log.Write(LogLevel.Success, "bios", $"Read {dump.Settings.Count} BIOS settings", "log.biosRead", new() { ["n"] = dump.Settings.Count.ToString() });
        return dump;
    }

    public static BiosDump? Cached()
    {
        if (_last != null) return _last.Value.Dump;
        var b = ListBackups().FirstOrDefault();
        return b == null ? null : LoadDump(Path.Combine(Paths.Bios, b.File));
    }

    /// <summary>Finds the setting a catalog BIOS tweak refers to and the option it targets.</summary>
    public static (BiosSetting Setting, BiosOption Option)? Match(BiosTweak t, BiosDump dump)
    {
        try
        {
            var q = new Regex(t.QuestionPattern, RegexOptions.IgnoreCase);
            var o = new Regex(t.TargetOptionPattern, RegexOptions.IgnoreCase);
            foreach (var s in dump.Settings.Where(s => q.IsMatch(s.Question)))
                if (s.Options.FirstOrDefault(x => o.IsMatch(x.Label)) is { } opt) return (s, opt);
        }
        catch (ArgumentException) { }
        return null;
    }

    /// <summary>Writes only the changed settings (header kept for SCEWIN's HII CRC check), then verifies by re-export.</summary>
    public static async Task<BiosApplyResult> Apply(IReadOnlyList<BiosChange> changes)
    {
        Api.RequireFeature(f => f.Bios);
        if (_last == null) throw new MiguException("READ_FIRST", "Read the BIOS settings first.");
        var (dump, blocks) = _last.Value;
        var outBlocks = new List<string>();
        foreach (var c in changes)
        {
            var s = dump.Settings.FirstOrDefault(x => x.Index == c.Index) ?? throw new MiguException("UNKNOWN", $"Unknown setting #{c.Index}");
            var b = blocks[c.Index];
            if (c.Option != null)
            {
                if (s.Options.All(o => o.Value != c.Option)) throw new MiguException("INVALID", $"Invalid option for {s.Question}");
                b = b.Replace("*[", "[");
                b = new Regex($@"\[{Regex.Escape(c.Option)}\]").Replace(b, $"*[{c.Option}]", 1);
            }
            else if (c.Numeric != null && s.Numeric != null)
            {
                if (!Regex.IsMatch(c.Numeric, "^[0-9A-Fa-fx]+$")) throw new MiguException("INVALID", $"Invalid value for {s.Question}");
                b = Regex.Replace(b, @"(^\s*Value\s*=\s*<)[^>]*(>)", m => m.Groups[1].Value + c.Numeric + m.Groups[2].Value, RegexOptions.Multiline);
            }
            outBlocks.Add(b);
        }
        var ts = Stamp();
        var importFile = Path.Combine(Paths.Bios, $"import-{ts}.txt");
        var verifyFile = Path.Combine(Paths.Bios, $"nvram-{ts}.txt");
        var text = dump.Header + "\n" + string.Join("\n\n", outBlocks) + "\n";
        File.WriteAllText(importFile, text.Replace("\r\n", "\n").Replace("\n", "\r\n"), Latin1);
        var r = await PowerShell.RunJson(Script($$"""
            $imp = Run-Sce @('/i', '/s', {{PowerShell.Str(importFile)}})
            $exp = Run-Sce @('/o', '/s', {{PowerShell.Str(verifyFile)}})
            Out-Json @{ imp = $imp; exp = $exp }
            """), elevated: true, timeoutSec: 300);
        try { File.Delete(importFile); } catch { }
        if (!File.Exists(verifyFile)) throw new MiguException("SCEWIN_VERIFY", "SCEWIN did not confirm the changes.");
        var after = LoadDump(verifyFile);
        var results = changes.Select(c =>
        {
            var s = after.Settings.FirstOrDefault(x => x.Index == c.Index);
            var ok = c.Option != null ? s?.Options.FirstOrDefault(o => o.Current)?.Value == c.Option : s?.Numeric == c.Numeric;
            return new BiosChangeResult(c.Index, dump.Settings.First(x => x.Index == c.Index).Question, ok);
        }).ToList();
        // The re-export is the source of truth; SCEWIN's exit code alone is not reliable across versions.
        var allOk = results.All(x => x.Ok);
        var impOut = r?["imp"].S("out") ?? "";
        Log.Write(allOk ? LogLevel.Success : LogLevel.Error, "bios", $"{(allOk ? "Applied" : "Problem applying")} {changes.Count} BIOS setting(s); restart required",
            allOk ? "log.biosApplied" : "log.biosApplyFailed", new() { ["n"] = changes.Count.ToString() },
            string.Join("; ", results.Select(x => $"{x.Question}: {(x.Ok ? "ok" : "not confirmed")}")) + (r?["imp"].L("code") != 0 ? " | " + impOut.Trim() : ""));
        return new BiosApplyResult(allOk, results, after, impOut);
    }

    /// <summary>Re-imports a complete earlier export.</summary>
    public static async Task<BiosApplyResult> Restore(string file)
    {
        Api.RequireFeature(f => f.Bios);
        var src = Path.Combine(Paths.Bios, Path.GetFileName(file));
        if (!File.Exists(src)) throw new MiguException("NOT_FOUND", "Backup not found.");
        var verifyFile = Path.Combine(Paths.Bios, $"nvram-{Stamp()}.txt");
        var r = await PowerShell.RunJson(Script($$"""
            $imp = Run-Sce @('/i', '/s', {{PowerShell.Str(src)}})
            $exp = Run-Sce @('/o', '/s', {{PowerShell.Str(verifyFile)}})
            Out-Json @{ imp = $imp }
            """), elevated: true, timeoutSec: 300);
        var ok = r?["imp"].L("code") == 0;
        var o = r?["imp"].S("out") ?? "";
        Log.Write(ok ? LogLevel.Success : LogLevel.Error, "bios", $"{(ok ? "Restored" : "Failed to restore")} BIOS settings from {Path.GetFileName(file)}", ok ? "log.biosRestored" : "log.biosRestoreFailed", details: o.Trim());
        return new BiosApplyResult(ok, new(), File.Exists(verifyFile) ? LoadDump(verifyFile) : Cached(), o);
    }
}
