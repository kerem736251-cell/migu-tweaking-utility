using System.Text.Json;
using System.Text.Json.Nodes;

namespace Migu.Core;

/// <summary>
/// Applies and reverts catalog tweaks. Every action records the previous system state in a backup file so it can be
/// restored exactly; if one action of a tweak fails, the actions already done for that tweak are rolled back.
/// </summary>
public static class Tweaks
{
    static readonly Dictionary<string, string> Hives = new(StringComparer.OrdinalIgnoreCase)
    {
        ["HKLM"] = "HKEY_LOCAL_MACHINE", ["HKCU"] = "HKEY_CURRENT_USER", ["HKCR"] = "HKEY_CLASSES_ROOT", ["HKU"] = "HKEY_USERS",
    };

    static string NormPath(string p)
    {
        var parts = p.Replace('/', '\\').Split('\\');
        parts[0] = Hives.TryGetValue(parts[0], out var h) ? h : parts[0].ToUpperInvariant();
        return string.Join('\\', parts);
    }

    static string Type(JsonObject a) => a["type"]?.ToString() ?? "";

    static JsonObject Normalize(JsonObject a)
    {
        var c = (JsonObject)a.DeepClone();
        if (Type(c) == "reg") c["path"] = NormPath(c["path"]!.ToString());
        return c;
    }

    public static bool NeedsAdmin(JsonObject a) => Type(a) switch
    {
        "reg" => !NormPath(a["path"]!.ToString()).StartsWith("HKEY_CURRENT_USER"),
        "ps" => a.B("admin"),
        _ => true,
    };

    sealed class Backup { public string TweakId { get; set; } = ""; public long AppliedAt { get; set; } public Dictionary<string, JsonNode?> Actions { get; set; } = new(); }

    static string BackupFile(string id) => Path.Combine(Paths.Backups, string.Concat(id.Select(ch => char.IsLetterOrDigit(ch) || ch is '_' or '.' or '-' ? ch : '_')) + ".json");
    static Backup? ReadBackup(string id) { try { return JsonSerializer.Deserialize<Backup>(File.ReadAllText(BackupFile(id)), Json.Options); } catch { return null; } }
    public static bool HasBackup(string id) => File.Exists(BackupFile(id));

    static List<Tweak> Unlocked(IEnumerable<string> ids)
    {
        var cat = Api.Catalog ?? throw new MiguException("NOT_SIGNED_IN", "Catalog not loaded. Please sign in again.");
        var set = ids.ToHashSet();
        var list = cat.Tweaks.Where(t => !t.Locked && set.Contains(t.Id)).ToList();
        var missing = set.Where(id => list.All(t => t.Id != id)).ToList();
        if (missing.Count > 0) throw new MiguException("LOCKED", "Not permitted or unknown: " + string.Join(", ", missing));
        return list;
    }

    // ------------------------------------------------------------------ detection

    public static async Task<Dictionary<string, TweakStatus>> Detect()
    {
        var cat = Api.Catalog;
        var outMap = new Dictionary<string, TweakStatus>();
        if (cat == null) return outMap;
        var items = new List<object>();
        foreach (var t in cat.Tweaks)
        {
            if (t.Locked) { outMap[t.Id] = TweakStatus.Locked; continue; }
            for (var i = 0; i < t.Actions!.Count; i++)
                if (Type(t.Actions[i]) != "nvidia") items.Add(new { tweakId = t.Id, idx = i, action = Normalize(t.Actions[i]) });
        }
        var states = new Dictionary<string, List<string>>();
        if (items.Count > 0)
        {
            var res = await PowerShell.RunJson($$"""
                {{PowerShell.Engine}}
                $items = @({{PowerShell.JsonArg(items)}})
                $res = @()
                foreach ($it in $items) {
                  try { $r = Test-Action $it.action; $res += @{ t = $it.tweakId; i = $it.idx; s = $r.state } }
                  catch { $res += @{ t = $it.tweakId; i = $it.idx; s = 'error' } }
                }
                Out-Json $res
                """, timeoutSec: 90);
            foreach (var r in PowerShell.AsArray(res))
            {
                var key = r.S("t");
                if (!states.TryGetValue(key, out var l)) states[key] = l = new();
                l.Add(r.S("s"));
            }
        }
        var nv = Gpu.CachedState();
        foreach (var t in cat.Tweaks)
        {
            if (t.Locked) continue;
            var s = states.TryGetValue(t.Id, out var l) ? new List<string>(l) : new List<string>();
            foreach (var a in t.Actions!.Where(a => Type(a) == "nvidia"))
            {
                if (nv == null) { s.Add("unknown"); continue; }
                var cur = nv.TryGetValue(Gpu.SettingId(a), out var v) ? v : Gpu.Value(a, "defaultValue");
                s.Add(cur == Gpu.Value(a) ? "applied" : "not_applied");
            }
            var rel = s.Where(x => x != "na").ToList();
            outMap[t.Id] = rel.Count == 0 ? TweakStatus.Unavailable
                : rel.Any(x => x is "unknown" or "error") ? TweakStatus.Unknown
                : rel.All(x => x == "applied") ? TweakStatus.Applied
                : rel.All(x => x == "not_applied") ? TweakStatus.NotApplied
                : TweakStatus.Partial;
        }
        return outMap;
    }

    // ------------------------------------------------------------------ restore point

    static DateTime _lastRestorePoint = DateTime.MinValue;

    const string RestorePointPs = """
        $__rp = 'skipped'
        try {
          $k = 'HKLM:\SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore'
          $old = (Get-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue).SystemRestorePointCreationFrequency
          New-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -PropertyType DWord -Value 0 -Force | Out-Null
          try { Checkpoint-Computer -Description 'Migu Tweaking Utility' -RestorePointType MODIFY_SETTINGS -WarningAction Stop; $__rp = 'created' }
          finally {
            if ($null -eq $old) { Remove-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -ErrorAction SilentlyContinue }
            else { New-ItemProperty -Path $k -Name SystemRestorePointCreationFrequency -PropertyType DWord -Value $old -Force | Out-Null }
          }
        } catch { $__rp = 'failed: ' + $_.Exception.Message }
        """;

    static string MaybeRestorePointPs()
    {
        if (!SettingsStore.Current.CreateRestorePoint) return "$__rp = 'disabled'";
        if (DateTime.Now - _lastRestorePoint < TimeSpan.FromMinutes(30)) return "$__rp = 'recent'";
        return RestorePointPs;
    }

    /// <summary>Creates a restore point on its own (before driver installs and BIOS imports).</summary>
    public static async Task<(bool Ok, string Message)> CreateRestorePoint()
    {
        var r = await PowerShell.RunJson(RestorePointPs + "\nOut-Json @{ rp = $__rp }", elevated: true, timeoutSec: 180);
        var rp = r.S("rp");
        var ok = rp == "created";
        if (ok) _lastRestorePoint = DateTime.Now;
        Log.Write(ok ? LogLevel.Success : LogLevel.Warning, "system", ok ? "System restore point created" : $"Restore point not created: {rp}", ok ? "log.restorePoint" : "log.restorePointFailed");
        return (ok, rp);
    }

    // ------------------------------------------------------------------ apply / revert

    sealed record Item(string TweakId, int Idx, JsonObject Action, JsonNode? Prev = null);
    sealed record BatchResult(string TweakId, bool Ok, string? Error, JsonObject? Prev);

    static async Task<List<BatchResult>> RunBatch(bool apply, List<Item> items, bool elevated, bool withRestorePoint)
    {
        if (items.Count == 0) return new();
        var rp = elevated && withRestorePoint ? MaybeRestorePointPs() : "$__rp = 'none'";
        var payload = items.Select(i => new { tweakId = i.TweakId, idx = i.Idx, action = i.Action, prev = i.Prev }).ToList();
        var body = apply ? """
            $res = @()
            foreach ($g in ($items | Group-Object tweakId)) {
              $done = @()
              $failed = $null
              foreach ($it in $g.Group) {
                try { $prev = Invoke-Action $it.action; $done += @{ it = $it; prev = $prev } }
                catch { $failed = "$($it.action.type) #$($it.idx): $($_.Exception.Message)"; break }
              }
              if ($failed) {
                [array]::Reverse($done)
                foreach ($d in $done) { try { Restore-Action $d.it.action $d.prev } catch {} }
                $res += @{ tweakId = $g.Name; ok = $false; error = $failed }
              } else {
                $prevs = @{}
                foreach ($d in $done) { $prevs["$($d.it.idx)"] = $d.prev }
                $res += @{ tweakId = $g.Name; ok = $true; prev = $prevs }
              }
            }
            """ : """
            $res = @()
            foreach ($g in ($items | Group-Object tweakId)) {
              $err = $null
              $list = @($g.Group); [array]::Reverse($list)
              foreach ($it in $list) {
                try { Restore-Action $it.action $it.prev } catch { $err = "$($it.action.type) #$($it.idx): $($_.Exception.Message)" }
              }
              $res += @{ tweakId = $g.Name; ok = ($null -eq $err); error = $err }
            }
            """;
        var outNode = await PowerShell.RunJson($"{PowerShell.Engine}\n{rp}\n$items = @({PowerShell.JsonArg(payload)})\n{body}\nOut-Json @{{ res = $res; rp = $__rp }}", elevated, 300);
        var rpRes = outNode.S("rp");
        if (rpRes == "created") _lastRestorePoint = DateTime.Now;
        else if (rpRes.StartsWith("failed")) Log.Write(LogLevel.Warning, "system", $"Restore point not created: {rpRes}", "log.restorePointFailed");
        return PowerShell.AsArray(outNode?["res"]).Select(r => new BatchResult(r.S("tweakId"), r.B("ok"), r["error"]?.ToString(), r["prev"] as JsonObject)).ToList();
    }

    sealed class Merge { public bool Ok = true; public string? Error; public Dictionary<string, JsonNode?> Prev = new(); }

    public static async Task<List<OpResult>> Apply(IEnumerable<string> ids)
    {
        var tweaks = Unlocked(ids);
        List<Item> user = new(), admin = new();
        var nv = new List<(string TweakId, int Idx, JsonObject Action)>();
        foreach (var t in tweaks)
            for (var i = 0; i < t.Actions!.Count; i++)
            {
                var a = t.Actions[i];
                if (Type(a) == "nvidia") nv.Add((t.Id, i, a));
                else (NeedsAdmin(a) ? admin : user).Add(new Item(t.Id, i, Normalize(a)));
            }

        var merged = new Dictionary<string, Merge>();
        void Take(string id, bool ok, string? error, IEnumerable<KeyValuePair<string, JsonNode?>>? prev)
        {
            if (!merged.TryGetValue(id, out var m)) merged[id] = m = new Merge();
            if (!ok) { m.Ok = false; m.Error = (m.Error != null ? m.Error + "; " : "") + error; }
            if (prev != null) foreach (var kv in prev) m.Prev[kv.Key] = kv.Value?.DeepClone();
        }

        foreach (var r in await RunBatch(true, admin, true, true)) Take(r.TweakId, r.Ok, r.Error, r.Prev);
        foreach (var r in await RunBatch(true, user, false, false)) Take(r.TweakId, r.Ok, r.Error, r.Prev);
        if (nv.Count > 0)
        {
            try
            {
                var prev = await Gpu.ApplySettings(nv.Select(n => n.Action).ToList());
                foreach (var n in nv)
                {
                    var p = prev.TryGetValue(Gpu.SettingId(n.Action), out var v) && v.HasValue ? JsonValue.Create(v.Value) : null;
                    Take(n.TweakId, true, null, new[] { new KeyValuePair<string, JsonNode?>(n.Idx.ToString(), new JsonObject { ["nv"] = p }) });
                }
            }
            catch (Exception e) { foreach (var n in nv) Take(n.TweakId, false, "NVIDIA: " + e.Message, null); }
        }

        var results = new List<OpResult>();
        foreach (var t in tweaks)
        {
            var m = merged.TryGetValue(t.Id, out var x) ? x : new Merge();
            if (m.Ok)
            {
                // Keep the oldest recorded state: re-applying must not overwrite the original values.
                var existing = ReadBackup(t.Id);
                var actions = new Dictionary<string, JsonNode?>(m.Prev);
                if (existing != null) foreach (var kv in existing.Actions) actions[kv.Key] = kv.Value;
                File.WriteAllText(BackupFile(t.Id), JsonSerializer.Serialize(new Backup { TweakId = t.Id, AppliedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(), Actions = actions }, Json.Options));
                Log.Write(LogLevel.Success, "tweak_apply", $"Applied tweak \"{t.Title.En}\"", "log.tweakApplied", new() { ["id"] = t.Id, ["name"] = t.Title.En });
            }
            else Log.Write(LogLevel.Error, "tweak_apply", $"Failed to apply \"{t.Title.En}\"", "log.tweakApplyFailed", new() { ["id"] = t.Id }, m.Error);
            results.Add(new OpResult(t.Id, m.Ok, m.Error, m.Ok ? t.RequiresRestart : null));
        }
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        HistoryStore.Push(results.Where(r => r.Ok).Select(r => new HistoryItem(r.Id, "apply", now)));
        await MaybeRestartExplorer(tweaks.Where((t, i) => results[i].Ok));
        return results;
    }

    public static async Task<List<OpResult>> Revert(IEnumerable<string> ids)
    {
        var tweaks = Unlocked(ids);
        List<Item> user = new(), admin = new();
        var nv = new List<(string TweakId, NvSetting Setting)>();
        foreach (var t in tweaks)
        {
            var b = ReadBackup(t.Id);
            for (var i = 0; i < t.Actions!.Count; i++)
            {
                var a = t.Actions[i];
                JsonNode? prev = null;
                b?.Actions.TryGetValue(i.ToString(), out prev);
                if (Type(a) == "nvidia")
                {
                    uint value = Gpu.Value(a, "defaultValue");
                    if (prev?["nv"] is JsonValue pv) value = (uint)(long)pv.GetValue<double>();
                    nv.Add((t.Id, new NvSetting(Gpu.SettingId(a), value)));
                }
                else (NeedsAdmin(a) ? admin : user).Add(new Item(t.Id, i, Normalize(a), prev?.DeepClone()));
            }
        }
        var errors = new Dictionary<string, string>();
        void Take(BatchResult r) { if (!r.Ok) errors[r.TweakId] = (errors.TryGetValue(r.TweakId, out var e) ? e + "; " : "") + r.Error; }
        foreach (var r in await RunBatch(false, admin, true, false)) Take(r);
        foreach (var r in await RunBatch(false, user, false, false)) Take(r);
        if (nv.Count > 0)
        {
            try { await Gpu.RestoreSettings(nv.Select(n => n.Setting)); }
            catch (Exception e) { foreach (var n in nv) errors[n.TweakId] = "NVIDIA: " + e.Message; }
        }
        var results = tweaks.Select(t =>
        {
            errors.TryGetValue(t.Id, out var err);
            if (err == null)
            {
                try { File.Delete(BackupFile(t.Id)); } catch { }
                Log.Write(LogLevel.Success, "tweak_revert", $"Reverted tweak \"{t.Title.En}\"", "log.tweakReverted", new() { ["id"] = t.Id, ["name"] = t.Title.En });
            }
            else Log.Write(LogLevel.Error, "tweak_revert", $"Failed to revert \"{t.Title.En}\"", "log.tweakRevertFailed", new() { ["id"] = t.Id }, err);
            return new OpResult(t.Id, err == null, err, err == null ? t.RequiresRestart : null);
        }).ToList();
        var now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        HistoryStore.Push(results.Where(r => r.Ok).Select(r => new HistoryItem(r.Id, "revert", now)));
        await MaybeRestartExplorer(tweaks.Where((t, i) => results[i].Ok));
        return results;
    }

    static async Task MaybeRestartExplorer(IEnumerable<Tweak> tweaks)
    {
        if (!tweaks.Any(t => t.RequiresRestart == "explorer")) return;
        try
        {
            await PowerShell.RunJson("Stop-Process -Name explorer -Force -ErrorAction SilentlyContinue; Start-Sleep -Milliseconds 800; if (-not (Get-Process explorer -ErrorAction SilentlyContinue)) { Start-Process explorer.exe }; Out-Json $true");
        }
        catch { /* the change still applies on next sign-in */ }
    }
}
