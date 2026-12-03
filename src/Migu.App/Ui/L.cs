using System.Globalization;
using System.Text.Json;
using Migu.Core;

namespace Migu.App.Ui;

/// <summary>German and English strings. The language is stored in the settings and switches live.</summary>
public static class L
{
    static readonly Dictionary<string, Dictionary<string, string>> Dicts = new()
    {
        ["en"] = Load("en"),
        ["de"] = Load("de"),
    };

    static Dictionary<string, string> Load(string lang)
    {
        using var s = typeof(L).Assembly.GetManifestResourceStream($"lang.{lang}.json")!;
        return JsonSerializer.Deserialize<Dictionary<string, string>>(s) ?? new();
    }

    public static string Lang => SettingsStore.Current.Language;
    public static CultureInfo Culture => Lang == "de" ? new CultureInfo("de-DE") : new CultureInfo("en-US");

    public static bool Has(string key) => Dicts["en"].ContainsKey(key);

    public static string T(string key, params (string Key, object? Value)[] p)
    {
        var s = Dicts[Lang].TryGetValue(key, out var v) ? v : Dicts["en"].TryGetValue(key, out var e) ? e : key;
        foreach (var (k, val) in p) s = s.Replace("{" + k + "}", Convert.ToString(val, Culture));
        return s;
    }

    public static string Loc(Localized? l) => l?.Get(Lang) ?? "";

    public static string Date(DateTime d) => d.ToString(Lang == "de" ? "dd.MM.yyyy" : "MMM d, yyyy", Culture);
    public static string DateTime(DateTime d) => d.ToString(Lang == "de" ? "dd.MM.yyyy HH:mm" : "MMM d, yyyy h:mm tt", Culture);
    public static string DateTimeSec(DateTime d) => d.ToString(Lang == "de" ? "dd.MM.yyyy HH:mm:ss" : "MM/dd/yyyy h:mm:ss tt", Culture);
    public static string Date(string iso) => System.DateTime.TryParse(iso, CultureInfo.InvariantCulture, DateTimeStyles.AssumeLocal, out var d) ? Date(d) : iso;
    public static string FromMs(long ms) => DateTime(DateTimeOffset.FromUnixTimeMilliseconds(ms).LocalDateTime);

    public static string Bytes(long b)
    {
        if (b <= 0) return "0 B";
        string[] u = { "B", "KB", "MB", "GB", "TB" };
        var i = Math.Min(u.Length - 1, (int)Math.Floor(Math.Log(b) / Math.Log(1024)));
        return (b / Math.Pow(1024, i)).ToString(i >= 2 ? "0.0" : "0", Culture) + " " + u[i];
    }

    public static string Tier(Tier t) => T("tier." + Tiers.Key(t));
}
