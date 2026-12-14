using System.Text;
using System.Text.Json;
using Fwdtt.Core;

namespace Fwdtt.App;

internal static class LogCategories
{
    internal static readonly string[] All =
        ["VPN", "CONNECTION", "NETWORK", "DNS", "PROFILE", "IMPORT / EXPORT", "APPLICATION", "SYSTEM", "SECURITY"];

    internal static string For(string code, string message)
    {
        string value = (code + " " + message).ToLowerInvariant();
        if (value.Contains("dns", StringComparison.Ordinal)) return "DNS";
        if (value.Contains("security", StringComparison.Ordinal) || value.Contains("auth", StringComparison.Ordinal) ||
            value.Contains("доступ", StringComparison.Ordinal) || value.Contains("парол", StringComparison.Ordinal) ||
            value.Contains("ключ", StringComparison.Ordinal)) return "SECURITY";
        if (value.Contains("import", StringComparison.Ordinal) || value.Contains("export", StringComparison.Ordinal) ||
            value.Contains("импорт", StringComparison.Ordinal) || value.Contains("экспорт", StringComparison.Ordinal) ||
            value.Contains("документ", StringComparison.Ordinal) || value.Contains("ссылк", StringComparison.Ordinal)) return "IMPORT / EXPORT";
        if (value.Contains("profile", StringComparison.Ordinal) || value.Contains("профил", StringComparison.Ordinal) ||
            value.Contains("хеш", StringComparison.Ordinal)) return "PROFILE";
        if (value.Contains("route", StringComparison.Ordinal) || value.Contains("routing", StringComparison.Ordinal) ||
            value.Contains("маршрут", StringComparison.Ordinal) || value.Contains("сеть", StringComparison.Ordinal) ||
            value.Contains("network", StringComparison.Ordinal) || value.Contains("прокси", StringComparison.Ordinal)) return "NETWORK";
        if (value.Contains("vpn", StringComparison.Ordinal) || value.Contains("turn", StringComparison.Ordinal) ||
            value.Contains("wireguard", StringComparison.Ordinal) || value.Contains("каптч", StringComparison.Ordinal) ||
            value.Contains("captcha", StringComparison.Ordinal) || value.Contains("туннел", StringComparison.Ordinal)) return "VPN";
        if (value.Contains("connection", StringComparison.Ordinal) || value.Contains("connect", StringComparison.Ordinal) ||
            value.Contains("подключ", StringComparison.Ordinal) || value.Contains("отключ", StringComparison.Ordinal)) return "CONNECTION";
        if (value.Contains("application", StringComparison.Ordinal) || value.Contains("operation", StringComparison.Ordinal) ||
            value.Contains("приложен", StringComparison.Ordinal)) return "APPLICATION";
        return "SYSTEM";
    }

    internal static string Label(string level) => level switch
    {
        "success" => "SUCCESS",
        "warning" => "WARNING",
        "error" => "ERROR",
        "debug" => "DEBUG",
        _ => "INFO"
    };

    internal static string Status(string level) => level switch
    {
        "success" => "Успешно",
        "warning" => "Предупреждение",
        "error" => "Ошибка",
        "debug" => "Отладка",
        _ => "Информация"
    };
}

public sealed class AppLogEvent
{
    public long Timestamp { get; set; }
    public string Level { get; set; } = "info";
    public string Category { get; set; } = "SYSTEM";
    public string Message { get; set; } = "";
    public string Code { get; set; } = "";
    public int? Slot { get; set; }
    public string Source { get; set; } = "";
}

// Persistent, bounded application log. Entries are written as JSON lines so
// the page can survive restarts without a database, and rotation prevents an
// unbounded file from forming. Secrets are redacted before they reach disk.
internal sealed class AppLogStore
{
    private const int MaxEntries = 4000;
    private const long MaxFileBytes = 1_500_000;
    private static readonly Lazy<AppLogStore> Shared = new(() => new AppLogStore());
    private readonly object gate = new();
    private readonly List<AppLogEvent> entries = [];
    private readonly HashSet<string> seen = new(StringComparer.Ordinal);
    private int retentionDays = 30;

    internal static AppLogStore Instance => Shared.Value;
    internal string Directory { get; }
    internal string CurrentFile => Path.Combine(Directory, "events.jsonl");

    private AppLogStore()
    {
        Directory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Fwdtt", "logs");
        TryLoad();
    }

    internal AppLogEvent[] Snapshot()
    {
        lock (gate) return entries.OrderBy(x => x.Timestamp).ToArray();
    }

    internal void SetRetention(int days)
    {
        retentionDays = days is 7 or 90 ? days : 30;
        lock (gate) Trim();
    }

    internal void Append(long timestamp, string level, string category, int? slot, string message, string code = "", string source = "")
    {
        if (timestamp <= 0 || string.IsNullOrWhiteSpace(message)) return;
        level = level is "success" or "warning" or "error" or "debug" ? level : "info";
        category = LogCategories.All.Contains(category) ? category : LogCategories.For(code, message);
        string clean = new Redactor([]).Clean(message).Replace("\r", " ").Trim();
        if (clean.Length == 0) return;
        code = FailureDiagnostics.KnownCode(code) ? code : "";
        string key = source.Length > 0 ? source : $"{timestamp / 1000}|{level}|{slot}|{StableHash(clean)}";
        lock (gate)
        {
            if (!seen.Add(key)) return;
            var entry = new AppLogEvent { Timestamp = timestamp, Level = level, Category = category, Message = clean, Code = code, Slot = slot, Source = key };
            entries.Add(entry);
            Trim();
            Write(entry);
            if (seen.Count > MaxEntries * 2) RebuildSeen();
        }
    }

    internal void Clear()
    {
        lock (gate)
        {
            entries.Clear();
            seen.Clear();
            try
            {
                if (System.IO.Directory.Exists(Directory))
                    foreach (string file in System.IO.Directory.EnumerateFiles(Directory, "events*.jsonl")) File.Delete(file);
            }
            catch { /* The page still reports an empty in-memory log. */ }
        }
    }

    private void TryLoad()
    {
        try
        {
            if (!System.IO.Directory.Exists(Directory)) return;
            var loaded = new List<AppLogEvent>();
            foreach (string file in System.IO.Directory.EnumerateFiles(Directory, "events*.jsonl").OrderBy(x => x, StringComparer.Ordinal))
            {
                foreach (string line in File.ReadLines(file))
                {
                    if (line.Length == 0) continue;
                    try
                    {
                        var item = JsonSerializer.Deserialize<AppLogEvent>(line);
                        if (item != null && item.Timestamp > 0 && item.Message.Length > 0) loaded.Add(item);
                    }
                    catch (JsonException) { /* Skip a partially written line. */ }
                }
            }
            foreach (var item in loaded.OrderBy(x => x.Timestamp))
            {
                string key = item.Source.Length > 0 ? item.Source : $"{item.Timestamp / 1000}|{item.Level}|{item.Slot}|{StableHash(item.Message)}";
                if (seen.Add(key)) entries.Add(item);
            }
            Trim();
        }
        catch { /* Logging must never prevent the application from starting. */ }
    }

    private void Trim()
    {
        long cutoff = DateTimeOffset.UtcNow.AddDays(-retentionDays).ToUnixTimeMilliseconds();
        entries.RemoveAll(x => x.Timestamp < cutoff);
        if (entries.Count > MaxEntries) entries.RemoveRange(0, entries.Count - MaxEntries);
    }

    private void RebuildSeen()
    {
        seen.Clear();
        foreach (var item in entries) seen.Add(item.Source.Length > 0 ? item.Source : $"{item.Timestamp / 1000}|{item.Level}|{item.Slot}|{StableHash(item.Message)}");
    }

    private static string StableHash(string value)
    {
        uint hash = 2166136261;
        foreach (char c in value) { hash ^= c; hash *= 16777619; }
        return hash.ToString("x8");
    }

    private void Write(AppLogEvent entry)
    {
        try
        {
            System.IO.Directory.CreateDirectory(Directory);
            RotateIfNeeded();
            string line = JsonSerializer.Serialize(entry) + Environment.NewLine;
            File.AppendAllText(CurrentFile, line, Encoding.UTF8);
        }
        catch { /* Keep the in-memory entry even if disk is read-only. */ }
    }

    private void RotateIfNeeded()
    {
        try
        {
            var current = new FileInfo(CurrentFile);
            if (!current.Exists || current.Length < MaxFileBytes) return;
            string first = Path.Combine(Directory, "events.2.jsonl");
            string second = Path.Combine(Directory, "events.1.jsonl");
            if (File.Exists(first)) File.Delete(first);
            if (File.Exists(second)) File.Move(second, first);
            File.Move(CurrentFile, second);
        }
        catch { /* Rotation is best effort. */ }
    }
}
