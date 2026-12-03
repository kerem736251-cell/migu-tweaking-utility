using System.Globalization;
using System.Text.Json;
using Microsoft.Win32;

namespace Migu.Core;

public sealed class AppSettings
{
    public string Language { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "de" ? "de" : "en";
    public bool Animations { get; set; } = true;
    public bool ConfirmActions { get; set; } = true;
    public bool CreateRestorePoint { get; set; } = true;
    public bool InAppNotifications { get; set; } = true;
    public bool NativeNotifications { get; set; } = true;
    public bool LaunchAtLogin { get; set; }
    public bool StartMinimized { get; set; }
    public bool AutoCheckUpdates { get; set; } = true;
    public bool AutoDownloadUpdates { get; set; } = true;
    public bool RememberSession { get; set; } = true;
    public int KeepLogsDays { get; set; } = 90;
}

public static class SettingsStore
{
    static AppSettings? _cache;
    public static event Action<AppSettings>? Changed;

    public static AppSettings Current
    {
        get
        {
            if (_cache != null) return _cache;
            try { _cache = JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(Paths.Settings), Json.Options); } catch { }
            _cache ??= new AppSettings();
            if (_cache.Language is not ("en" or "de")) _cache.Language = "en";
            return _cache;
        }
    }

    public static void Save(Action<AppSettings>? mutate = null)
    {
        mutate?.Invoke(Current);
        File.WriteAllText(Paths.Settings, JsonSerializer.Serialize(Current, Json.Options));
        ApplyOs(Current);
        Changed?.Invoke(Current);
    }

    public static void Reset()
    {
        _cache = new AppSettings();
        Save();
    }

    const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    const string RunName = "MiguTweakingUtility";

    static void ApplyOs(AppSettings s)
    {
        try
        {
            using var k = Registry.CurrentUser.CreateSubKey(RunKey);
            var exe = Environment.ProcessPath;
            if (s.LaunchAtLogin && exe != null) k.SetValue(RunName, $"\"{exe}\"" + (s.StartMinimized ? " --minimized" : ""));
            else k.DeleteValue(RunName, false);
        }
        catch { /* not fatal */ }
    }
}

public sealed record HistoryItem(string Id, string Action, long Ts);

public static class HistoryStore
{
    public static List<HistoryItem> Recent()
    {
        try { return JsonSerializer.Deserialize<List<HistoryItem>>(File.ReadAllText(Paths.History), Json.Options) ?? new(); }
        catch { return new(); }
    }
    public static void Push(IEnumerable<HistoryItem> items)
    {
        var list = items.Concat(Recent()).Take(50).ToList();
        File.WriteAllText(Paths.History, JsonSerializer.Serialize(list, Json.Options));
    }
}
