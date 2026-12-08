using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;

namespace MiguShell;

public enum MenuTheme { System, Light, Dark }
public enum Corners { Round, Square }
public enum TaskbarLook { WindowsDefault, Opaque, Transparent, Blur, Acrylic }

/// <summary>User settings, stored as JSON in %AppData%\MiguShell\settings.json.</summary>
public sealed class Settings
{
    // Start menu
    public bool ReplaceStartMenu { get; set; } = true;
    public bool WinKeyOpensMenu { get; set; } = true;
    public bool StartButtonOpensMenu { get; set; } = true;
    public bool ShowFrequentApps { get; set; } = true;
    public int FrequentAppsCount { get; set; } = 8;
    public MenuTheme Theme { get; set; } = MenuTheme.System;
    public Corners Corners { get; set; } = Corners.Round;
    public bool UseAccentColor { get; set; } = true;
    public int MenuOpacityPercent { get; set; } = 100;
    public List<string> Pinned { get; set; } = new();
    public Dictionary<string, int> LaunchCounts { get; set; } = new();
    public List<string> RightColumn { get; set; } = new()
        { "user", "documents", "pictures", "music", "downloads", "-", "thispc", "network", "-", "settings", "controlpanel", "devices", "run" };

    // Taskbar look (runs live, no registry)
    public TaskbarLook TaskbarLook { get; set; } = TaskbarLook.WindowsDefault;
    public int TaskbarColor { get; set; } = 0x202020; // RGB
    public int TaskbarAlpha { get; set; } = 200;

    // General
    public bool RunAtLogon { get; set; } = true;
    public bool FirstRunDone { get; set; }

    // ------------------------------------------------------------------ persistence
    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "MiguShell");
    private static string FilePath => Path.Combine(Folder, "settings.json");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath), Json) ?? new Settings();
        }
        catch (Exception ex) { Log.Write("Settings load failed: " + ex.Message); }
        return new Settings();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Folder);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
            File.Move(tmp, FilePath, true);
        }
        catch (Exception ex) { Log.Write("Settings save failed: " + ex.Message); }
    }
}

internal static class Log
{
    private static readonly object Gate = new();
    public static void Write(string msg)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Settings.Folder);
                var path = Path.Combine(Settings.Folder, "migushell.log");
                if (File.Exists(path) && new FileInfo(path).Length > 512 * 1024) File.Delete(path);
                File.AppendAllText(path, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss} {msg}{Environment.NewLine}");
            }
        }
        catch { /* logging must never crash the shell */ }
    }
}
