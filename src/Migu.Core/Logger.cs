using System.Text;
using System.Text.Json;

namespace Migu.Core;

public enum LogLevel { Info, Success, Warning, Error }

public sealed class LogEntry
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public long Ts { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public LogLevel Level { get; set; }
    /// <summary>tweak_apply, tweak_revert, cleanup, driver_download, driver_install, update, auth, bios, gpu, apps, system, error</summary>
    public string Type { get; set; } = "system";
    public string Message { get; set; } = "";
    public string? Key { get; set; }
    public Dictionary<string, string>? Params { get; set; }
    public string? Details { get; set; }
    public DateTime Time => DateTimeOffset.FromUnixTimeMilliseconds(Ts).LocalDateTime;
}

public static class Log
{
    static readonly object Gate = new();
    static string FilePath => Path.Combine(Paths.Logs, "activity.jsonl");
    public static event Action<LogEntry>? Added;

    public static LogEntry Write(LogLevel level, string type, string message, string? key = null, Dictionary<string, string>? p = null, string? details = null)
    {
        var e = new LogEntry { Level = level, Type = type, Message = message, Key = key, Params = p, Details = details };
        lock (Gate) { try { File.AppendAllText(FilePath, JsonSerializer.Serialize(e, Json.Options) + "\n"); } catch { } }
        Added?.Invoke(e);
        return e;
    }

    public static List<LogEntry> ReadAll()
    {
        var list = new List<LogEntry>();
        string[] lines;
        lock (Gate) { try { lines = File.ReadAllLines(FilePath); } catch { return list; } }
        foreach (var l in lines)
        {
            if (string.IsNullOrWhiteSpace(l)) continue;
            try { if (JsonSerializer.Deserialize<LogEntry>(l, Json.Options) is { } e) list.Add(e); } catch { }
        }
        list.Reverse();
        return list;
    }

    public static void Prune(int days)
    {
        if (days <= 0) return;
        var cutoff = DateTimeOffset.UtcNow.AddDays(-days).ToUnixTimeMilliseconds();
        var keep = ReadAll().Where(e => e.Ts >= cutoff).Reverse().Select(e => JsonSerializer.Serialize(e, Json.Options));
        lock (Gate) File.WriteAllText(FilePath, string.Join("\n", keep) + "\n");
    }

    public static void Clear() { lock (Gate) File.WriteAllText(FilePath, ""); }

    public static void Export(string path, string format, IEnumerable<LogEntry> entries)
    {
        var sb = new StringBuilder();
        static string Esc(string? s) => "\"" + (s ?? "").Replace("\"", "\"\"") + "\"";
        switch (format)
        {
            case "json": sb.Append(JsonSerializer.Serialize(entries, new JsonSerializerOptions(Json.Options) { WriteIndented = true })); break;
            case "csv":
                sb.AppendLine("timestamp,level,type,message,details");
                foreach (var e in entries) sb.AppendLine(string.Join(",", Esc(e.Time.ToString("s")), Esc(e.Level.ToString()), Esc(e.Type), Esc(e.Message), Esc(e.Details)));
                break;
            default:
                foreach (var e in entries) sb.AppendLine($"[{e.Time:yyyy-MM-dd HH:mm:ss}] {e.Level,-7} {e.Type,-16} {e.Message}{(e.Details != null ? " | " + e.Details : "")}");
                break;
        }
        File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
    }
}
