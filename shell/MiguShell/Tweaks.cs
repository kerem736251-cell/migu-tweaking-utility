using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32;

namespace MiguShell;

/// <summary>One registry value a tweak writes. Default is what Windows ships with (null = value absent).</summary>
public sealed record RegValue(string Path, string? Name, object Value, RegistryValueKind Kind, object? Default);

public sealed class Tweak
{
    public required string Id { get; init; }
    public required string Group { get; init; }
    public required string Title { get; init; }
    public string Description { get; init; } = "";
    public List<RegValue> Values { get; init; } = new();
    /// <summary>For the classic context menu: the key itself is the tweak, removing it restores Windows 11 behaviour.</summary>
    public string? CreateKey { get; init; }
    public bool RestartExplorer { get; init; }
    public int MinBuild { get; init; }
    public Func<bool>? CustomIsOn { get; init; }
    public Action<bool>? CustomSet { get; init; }

    public bool NeedsAdmin => Values.Any(v => v.Path.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase));
    public bool Supported => Environment.OSVersion.Version.Build >= MinBuild;
}

/// <summary>
/// The Windows 11 UI tweaks offered by Migu Shell. Each only uses settings Windows itself reads; nothing patches system
/// files. Before the first change of a value its previous state is saved to %AppData%\MiguShell\backup.json, and
/// "Zurücksetzen" restores exactly that state.
/// </summary>
internal static class Tweaks
{
    private const string ADV = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced";
    private const string PERS = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";
    private const string EXPL = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer";
    private const string CLSID = @"HKCU\Software\Classes\CLSID";

    private static RegValue Dw(string path, string name, int value, int? def) => new(path, name, value, RegistryValueKind.DWord, def);

    public static readonly (string id, string title)[] Groups =
    {
        ("taskbar", "Taskleiste"),
        ("start", "Windows-Startmenü"),
        ("explorer", "Datei-Explorer"),
        ("look", "Darstellung"),
    };

    public static readonly List<Tweak> All = new()
    {
        // ------------------------------------------------------------------ taskbar
        new() { Id = "tb.left", Group = "taskbar", Title = "Taskleiste linksbündig", Description = "Start-Knopf und Symbole sitzen links wie bei Windows 10.",
            Values = { Dw(ADV, "TaskbarAl", 0, 1) } },
        new() { Id = "tb.search", Group = "taskbar", Title = "Suchfeld ausblenden", Description = "Entfernt Suche/Suchsymbol aus der Taskleiste. Suchen geht weiter über das Startmenü.",
            Values = { Dw(@"HKCU\Software\Microsoft\Windows\CurrentVersion\Search", "SearchboxTaskbarMode", 0, 1) } },
        new() { Id = "tb.taskview", Group = "taskbar", Title = "Aktive Anwendungen-Knopf ausblenden", Description = "Blendet den Task-View-Knopf aus. Win+Tab funktioniert weiter.",
            Values = { Dw(ADV, "ShowTaskViewButton", 0, 1) } },
        new() { Id = "tb.widgets", Group = "taskbar", Title = "Widgets ausschalten", Description = "Schaltet Widgets per Richtlinie ab (braucht Adminrechte, wirkt auch auf 24H2).",
            Values = { Dw(@"HKLM\SOFTWARE\Policies\Microsoft\Dsh", "AllowNewsAndInterests", 0, null) } },
        new() { Id = "tb.copilot", Group = "taskbar", Title = "Copilot-Knopf ausblenden",
            Values = { Dw(ADV, "ShowCopilotButton", 0, null) } },
        new() { Id = "tb.nevercombine", Group = "taskbar", Title = "Taskleisten-Schaltflächen nie gruppieren", Description = "Zeigt jedes Fenster mit Titel, wie die klassische Taskleiste. Ab Windows 11 23H2.",
            MinBuild = 22631, Values = { Dw(ADV, "TaskbarGlomLevel", 2, 0), Dw(ADV, "MMTaskbarGlomLevel", 2, 0) } },
        new() { Id = "tb.seconds", Group = "taskbar", Title = "Sekunden in der Uhr anzeigen", MinBuild = 22621,
            Values = { Dw(ADV, "ShowSecondsInSystemClock", 1, 0) } },
        new() { Id = "tb.endtask", Group = "taskbar", Title = "„Task beenden“ im Rechtsklick der Taskleiste", MinBuild = 22631,
            Values = { Dw(ADV + @"\TaskbarDeveloperSettings", "TaskbarEndTask", 1, 0) } },
        new() { Id = "tb.autohide", Group = "taskbar", Title = "Taskleiste automatisch ausblenden",
            CustomIsOn = () => StuckRects(null), CustomSet = on => StuckRects(on), RestartExplorer = true },
        new() { Id = "tb.anim", Group = "taskbar", Title = "Taskleisten-Animationen aus", Description = "Symbole erscheinen sofort statt einzugleiten.",
            Values = { Dw(ADV, "TaskbarAnimations", 0, 1) } },

        // ------------------------------------------------------------------ native Start
        new() { Id = "st.norecs", Group = "start", Title = "„Empfohlen“ leeren", Description = "Windows-Start zeigt keine zuletzt geöffneten Dateien und App-Tipps mehr.",
            Values = { Dw(ADV, "Start_TrackDocs", 0, 1), Dw(ADV, "Start_IrisRecommendations", 0, 1) } },
        new() { Id = "st.morepins", Group = "start", Title = "Mehr angeheftete Apps im Windows-Start", MinBuild = 22621,
            Values = { Dw(ADV, "Start_Layout", 1, 0) } },
        new() { Id = "st.noaccount", Group = "start", Title = "Konto-Hinweise im Start ausblenden", MinBuild = 22621,
            Values = { Dw(ADV, "Start_AccountNotifications", 0, 1) } },

        // ------------------------------------------------------------------ explorer
        new() { Id = "ex.classicmenu", Group = "explorer", Title = "Klassisches Rechtsklick-Menü", Description = "Zeigt sofort das volle Kontextmenü statt „Weitere Optionen anzeigen“.",
            CreateKey = CLSID + @"\{86ca1aa0-34aa-4e8b-a509-50c905bae2a2}\InprocServer32", RestartExplorer = true },
        new() { Id = "ex.ext", Group = "explorer", Title = "Dateiendungen anzeigen", Values = { Dw(ADV, "HideFileExt", 0, 1) } },
        new() { Id = "ex.hidden", Group = "explorer", Title = "Versteckte Dateien anzeigen", Values = { Dw(ADV, "Hidden", 1, 2) } },
        new() { Id = "ex.thispc", Group = "explorer", Title = "Explorer öffnet „Dieser PC“", Values = { Dw(ADV, "LaunchTo", 1, 2) } },
        new() { Id = "ex.compact", Group = "explorer", Title = "Kompakte Ansicht", Description = "Weniger Abstand zwischen Einträgen, wie bei Windows 10.",
            Values = { Dw(ADV, "UseCompactMode", 1, 0) } },
        new() { Id = "ex.nohome", Group = "explorer", Title = "„Start“ (Home) im Navigationsbereich ausblenden", RestartExplorer = true,
            Values = { Dw(CLSID + @"\{f874310e-b6b7-47dc-bc84-b9e6b38f5903}", "System.IsPinnedToNameSpaceTree", 0, null) } },
        new() { Id = "ex.nogallery", Group = "explorer", Title = "„Katalog“ (Gallery) ausblenden", RestartExplorer = true, MinBuild = 22621,
            Values = { Dw(CLSID + @"\{e88865ea-0e1c-4e20-9aa6-edcd0212c87c}", "System.IsPinnedToNameSpaceTree", 0, null) } },
        new() { Id = "ex.fullpath", Group = "explorer", Title = "Vollständigen Pfad in der Titelleiste",
            Values = { Dw(EXPL + @"\CabinetState", "FullPath", 1, 0) } },
        new() { Id = "ex.norecent", Group = "explorer", Title = "Zuletzt verwendete Dateien im Schnellzugriff aus",
            Values = { Dw(EXPL, "ShowRecent", 0, 1), Dw(EXPL, "ShowFrequent", 0, 1) } },

        // ------------------------------------------------------------------ look
        new() { Id = "lk.dark", Group = "look", Title = "Dunkler Modus (System und Apps)",
            Values = { Dw(PERS, "AppsUseLightTheme", 0, 1), Dw(PERS, "SystemUsesLightTheme", 0, 1) } },
        new() { Id = "lk.accent", Group = "look", Title = "Akzentfarbe auf Start und Taskleiste", Description = "Funktioniert nur im dunklen Systemmodus.",
            Values = { Dw(PERS, "ColorPrevalence", 1, 0) } },
        new() { Id = "lk.notransparency", Group = "look", Title = "Transparenzeffekte aus", Description = "Spart etwas DWM-Last.",
            Values = { Dw(PERS, "EnableTransparency", 0, 1) } },
        new() { Id = "lk.nosnapflyout", Group = "look", Title = "Snap-Layouts-Popup am Maximieren-Knopf aus",
            Values = { Dw(ADV, "EnableSnapAssistFlyout", 0, 1) } },
        new() { Id = "lk.noanim", Group = "look", Title = "Fenster-Animationen beim Minimieren aus",
            Values = { new RegValue(@"HKCU\Control Panel\Desktop\WindowMetrics", "MinAnimate", "0", RegistryValueKind.String, "1") } },
    };

    public static Tweak? Get(string id) => All.FirstOrDefault(t => t.Id == id);

    /// <summary>Presets: which tweaks are on. Tweaks not listed are reset to the Windows default.</summary>
    public static readonly Dictionary<string, string[]> Presets = new()
    {
        ["Klassisch (Windows 7/10-Stil)"] = new[] { "tb.left", "tb.search", "tb.taskview", "tb.widgets", "tb.copilot", "tb.nevercombine", "tb.endtask",
            "ex.classicmenu", "ex.ext", "ex.thispc", "ex.compact", "ex.nohome", "ex.nogallery", "st.norecs" },
        ["Aufgeräumtes Windows 11"] = new[] { "tb.search", "tb.taskview", "tb.widgets", "tb.copilot", "tb.endtask", "ex.classicmenu", "ex.ext", "st.norecs", "st.noaccount" },
        ["Windows-Standard"] = Array.Empty<string>(),
    };

    // ------------------------------------------------------------------ state
    public static bool IsOn(Tweak t)
    {
        try
        {
            if (t.CustomIsOn != null) return t.CustomIsOn();
            if (t.CreateKey != null) { using var k = OpenKey(t.CreateKey, false); return k != null; }
            return t.Values.All(v => Equals(Normalize(Read(v.Path, v.Name)), Normalize(v.Value)));
        }
        catch { return false; }
    }

    /// <summary>Applies or reverts a tweak. Returns false if it needs admin rights that were refused.</summary>
    public static bool Set(Tweak t, bool on)
    {
        if (t.NeedsAdmin && !IsAdmin())
            return RunElevated($"--tweak {t.Id} {(on ? 1 : 0)}");

        if (t.CustomSet != null) { t.CustomSet(on); return true; }
        if (t.CreateKey != null)
        {
            if (on) { using var k = OpenKey(t.CreateKey, true)!; k.SetValue("", "", RegistryValueKind.String); }
            else DeleteKeyTree(t.CreateKey.Substring(0, t.CreateKey.LastIndexOf('\\')));
            return true;
        }
        foreach (var v in t.Values)
        {
            if (on)
            {
                Backup.Remember(v.Path, v.Name);
                Write(v.Path, v.Name, v.Value, v.Kind);
            }
            else if (Backup.TryGet(v.Path, v.Name, out var saved))
            {
                if (saved.Exists) Write(v.Path, v.Name, saved.ToValue(), saved.Kind);
                else Delete(v.Path, v.Name);
                Backup.Forget(v.Path, v.Name);
            }
            else if (v.Default == null) Delete(v.Path, v.Name);
            else Write(v.Path, v.Name, v.Default, v.Kind);
        }
        return true;
    }

    /// <summary>
    /// Turns on the preset's tweaks. A tweak outside the preset is only turned off when Migu Shell turned it on
    /// (it has a backup), so settings the user made in Windows itself are left alone.
    /// </summary>
    public static void ApplyPreset(string name, Action<string>? progress = null)
    {
        var on = new HashSet<string>(Presets[name]);
        bool resetAll = on.Count == 0;
        Backup.Reload();
        // HKLM tweaks are batched into one elevated call so the user sees a single UAC prompt.
        var adminArgs = new List<string>();
        foreach (var t in All.Where(t => t.Supported))
        {
            bool want = on.Contains(t.Id);
            if (!want && !ChangedByMigu(t, resetAll)) continue;
            if (IsOn(t) == want) continue;
            progress?.Invoke(t.Title);
            if (t.NeedsAdmin && !IsAdmin()) adminArgs.Add($"{t.Id} {(want ? 1 : 0)}");
            else Set(t, want);
        }
        if (adminArgs.Count > 0) RunElevated("--tweak " + string.Join(" ", adminArgs));
    }

    private static bool ChangedByMigu(Tweak t, bool resetAll)
    {
        if (t.CreateKey != null) return resetAll;  // the classic menu key exists only because a tool created it
        if (t.CustomSet != null) return false;      // auto-hide is a personal choice, never touched by presets
        return t.Values.Any(v => Backup.TryGet(v.Path, v.Name, out _));
    }

    // ------------------------------------------------------------------ autohide (StuckRects3 byte 8)
    private static bool StuckRects(bool? set)
    {
        const string path = @"HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3";
        if (Read(path, "Settings") is not byte[] data || data.Length < 9) return false;
        if (set == null) return (data[8] & 0x01) != 0;
        data[8] = (byte)(set.Value ? (data[8] | 0x01) : (data[8] & ~0x01));
        Write(path, "Settings", data, RegistryValueKind.Binary);
        return set.Value;
    }

    // ------------------------------------------------------------------ registry helpers
    private static (RegistryKey hive, string sub) Split(string path)
    {
        int i = path.IndexOf('\\');
        var hive = path[..i].ToUpperInvariant() switch
        {
            "HKCU" or "HKEY_CURRENT_USER" => Registry.CurrentUser,
            "HKLM" or "HKEY_LOCAL_MACHINE" => Registry.LocalMachine,
            _ => throw new ArgumentException("Unknown hive in " + path),
        };
        return (hive, path[(i + 1)..]);
    }

    private static RegistryKey? OpenKey(string path, bool create)
    {
        var (hive, sub) = Split(path);
        return create ? hive.CreateSubKey(sub, true) : hive.OpenSubKey(sub, false);
    }

    public static object? Read(string path, string? name)
    {
        using var k = OpenKey(path, false);
        return k?.GetValue(name ?? "", null, RegistryValueOptions.DoNotExpandEnvironmentNames);
    }

    public static RegistryValueKind? KindOf(string path, string? name)
    {
        using var k = OpenKey(path, false);
        try { return k?.GetValueKind(name ?? ""); } catch { return null; }
    }

    private static void Write(string path, string? name, object value, RegistryValueKind kind)
    {
        using var k = OpenKey(path, true)!;
        k.SetValue(name ?? "", value, kind);
    }

    private static void Delete(string path, string? name)
    {
        var (hive, sub) = Split(path);
        using var k = hive.OpenSubKey(sub, true);
        k?.DeleteValue(name ?? "", false);
    }

    private static void DeleteKeyTree(string path)
    {
        var (hive, sub) = Split(path);
        try { hive.DeleteSubKeyTree(sub, false); } catch (Exception ex) { Log.Write("Delete key failed: " + ex.Message); }
    }

    private static object? Normalize(object? v) => v switch
    {
        int i => (long)i,
        uint u => (long)u,
        long l => l,
        string s when long.TryParse(s, out var n) => n,
        _ => v,
    };

    // ------------------------------------------------------------------ elevation
    public static bool IsAdmin()
    {
        using var id = WindowsIdentity.GetCurrent();
        return new WindowsPrincipal(id).IsInRole(WindowsBuiltInRole.Administrator);
    }

    private static bool RunElevated(string args)
    {
        try
        {
            var p = Process.Start(new ProcessStartInfo(Environment.ProcessPath!, args) { UseShellExecute = true, Verb = "runas" });
            p?.WaitForExit(30000);
            return p?.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; } // UAC cancelled
    }

    /// <summary>Entry point for the elevated helper: "--tweak id 1 id2 0 ...".</summary>
    public static int RunTweakArgs(string[] args)
    {
        int rc = 0;
        for (int i = 1; i + 1 < args.Length; i += 2)
        {
            var t = Get(args[i]);
            if (t == null) { rc = 2; continue; }
            try { Set(t, args[i + 1] == "1"); }
            catch (Exception ex) { Log.Write($"Elevated tweak {t.Id} failed: {ex.Message}"); rc = 1; }
        }
        return rc;
    }

    public static void RestartExplorer()
    {
        try
        {
            foreach (var p in Process.GetProcessesByName("explorer")) { try { p.Kill(); p.WaitForExit(3000); } catch { } }
            // Windows usually restarts the shell itself; start it if it did not.
            System.Threading.Thread.Sleep(1500);
            if (Process.GetProcessesByName("explorer").Length == 0)
                Process.Start(new ProcessStartInfo("explorer.exe") { UseShellExecute = true });
        }
        catch (Exception ex) { Log.Write("Explorer restart failed: " + ex.Message); }
    }
}

/// <summary>The value each registry entry had before Migu Shell first changed it.</summary>
internal static class Backup
{
    public sealed class Saved
    {
        public bool Exists { get; set; }
        public RegistryValueKind Kind { get; set; }
        public string? Text { get; set; }
        public long Number { get; set; }
        public string? Base64 { get; set; }

        public object ToValue() => Kind switch
        {
            RegistryValueKind.DWord => unchecked((int)Number),
            RegistryValueKind.QWord => Number,
            RegistryValueKind.Binary => Convert.FromBase64String(Base64 ?? ""),
            _ => Text ?? "",
        };
    }

    // HKLM values are only written by the elevated helper process, HKCU values by the app itself: one file each,
    // so the two processes never overwrite each other's backup.
    private static readonly Dictionary<string, Dictionary<string, Saved>> Files = new();

    private static string FileFor(string path) =>
        Path.Combine(Settings.Folder, path.StartsWith("HKLM", StringComparison.OrdinalIgnoreCase) ? "backup-hklm.json" : "backup.json");

    private static Dictionary<string, Saved> Data(string path)
    {
        var file = FileFor(path);
        if (Files.TryGetValue(file, out var d)) return d;
        try { d = File.Exists(file) ? JsonSerializer.Deserialize<Dictionary<string, Saved>>(File.ReadAllText(file)) : null; } catch { }
        d ??= new();
        Files[file] = d;
        return d;
    }

    public static void Reload() => Files.Clear();

    private static string Key(string path, string? name) => (path + "|" + (name ?? "")).ToLowerInvariant();

    public static void Remember(string path, string? name)
    {
        var key = Key(path, name);
        var data = Data(path);
        if (data.ContainsKey(key)) return; // keep the oldest (true original) value
        var v = Tweaks.Read(path, name);
        var s = new Saved { Exists = v != null, Kind = Tweaks.KindOf(path, name) ?? RegistryValueKind.DWord };
        switch (v)
        {
            case int i: s.Number = i; break;
            case long l: s.Number = l; break;
            case byte[] b: s.Base64 = Convert.ToBase64String(b); break;
            case string str: s.Text = str; break;
            case string[] arr: s.Text = string.Join("\n", arr); break;
        }
        data[key] = s;
        Save(path);
    }

    public static bool TryGet(string path, string? name, out Saved saved) => Data(path).TryGetValue(Key(path, name), out saved!);

    public static void Forget(string path, string? name) { if (Data(path).Remove(Key(path, name))) Save(path); }

    private static void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            File.WriteAllText(FileFor(path), JsonSerializer.Serialize(Data(path), new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex) { Log.Write("Backup save failed: " + ex.Message); }
    }
}
