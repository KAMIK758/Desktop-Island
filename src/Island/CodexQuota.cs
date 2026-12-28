using System.Buffers;
using System.Globalization;
using System.Text.Json;

namespace Island;

internal sealed class CodexQuota
{
    private sealed record Window(int Minutes, double Remaining, DateTimeOffset Reset)
    {
        public string Text
        {
            get
            {
                var duration = Minutes switch
                {
                    10080 => "本周",
                    > 0 when Minutes % 1440 == 0 => $"{Minutes / 1440} 天",
                    > 0 when Minutes % 60 == 0 => $"{Minutes / 60} 小时",
                    _ => $"{Minutes} 分钟"
                };
                return duration + "剩余 " + Remaining.ToString("0.#", CultureInfo.InvariantCulture) + "%";
            }
        }
    }
    private sealed record Sample(DateTimeOffset Time, Window[] Windows);
    private sealed record Cached(long Length, DateTime Stamp, DateTime Created, Sample? Value);
    private readonly Dictionary<string, Cached> cache = new();

    public void Clear() => cache.Clear();

    internal (string Quota, string Detail) Read(string home, IReadOnlyList<CodexTaskRow> rows, DateTimeOffset now)
    {
        Sample? latest = null;
        var since = now.AddMinutes(-30);
        foreach (var r in rows.Take(5))
        {
            if (r.UpdatedMs < since.ToUnixTimeMilliseconds()) break;
            try
            {
                var info = SessionFile(home, r);
                if (info == null) continue;
                if (!cache.TryGetValue(info.FullName, out var entry) ||
                    entry.Length != info.Length || entry.Stamp != info.LastWriteTimeUtc)
                {
                    if (cache.Count > 12) cache.Clear();
                    var newest = FindLastUsage(info.FullName);
                    // A tool result (for example a screenshot) can push a valid sample
                    // outside the bounded tail. Only carry it forward for the same
                    // append-only session file, owner and existing freshness window.
                    if (newest == null && entry != null && info.CreationTimeUtc == entry.Created &&
                        info.LastWriteTimeUtc >= entry.Stamp && info.Length > entry.Length)
                        newest = entry.Value;
                    entry = new(info.Length, info.LastWriteTimeUtc, info.CreationTimeUtc, newest);
                    cache[info.FullName] = entry;
                }
                if (entry.Value is { } s && s.Time >= since && s.Time <= now.AddSeconds(15) &&
                    (latest == null || latest.Time < s.Time)) latest = s;
            }
            catch (Exception) { /* A rotating or unreadable rollout must not break task tracking. */ }
        }
        var valid = latest?.Windows.Where(w => w.Reset > now).OrderBy(w => w.Remaining).ToArray();
        if (latest == null || valid == null || valid.Length == 0)
            return ("额度暂不可用", "近 30 分钟未收到有效的 Codex 额度记录");
        var detail = string.Join("\n", valid.Select(w => $"{w.Text} · {w.Reset.LocalDateTime:MM/dd HH:mm} 重置"));
        return (valid[0].Text, detail + $"\n本地记录 · {latest.Time.LocalDateTime:HH:mm}");
    }

    private static FileInfo? SessionFile(string home, CodexTaskRow row)
    {
        if (!Guid.TryParseExact(row.Thread, "D", out _)) return null;
        var local = row.File.StartsWith(@"\\?\", StringComparison.Ordinal) ? row.File[4..] : row.File;
        var root = Path.GetFullPath(Path.Combine(home, "sessions")) + Path.DirectorySeparatorChar;
        var path = Path.GetFullPath(local);
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        var file = new FileInfo(path);
        if (!file.Name.StartsWith("rollout-", StringComparison.Ordinal) ||
            !file.Name.EndsWith("-" + row.Thread + ".jsonl", StringComparison.OrdinalIgnoreCase) ||
            !file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
        for (var parent = file.Directory; parent != null && parent.FullName.Length >= root.Length - 1;
             parent = parent.Parent)
            if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
        return file;
    }

    private static Window? ParseWindow(JsonElement limits, string key)
    {
        if (!limits.TryGetProperty(key, out var w) || w.ValueKind != JsonValueKind.Object ||
            !w.TryGetProperty("used_percent", out var percent) || percent.ValueKind != JsonValueKind.Number ||
            !percent.TryGetDouble(out var used) || used is < 0 or > 100 ||
            !w.TryGetProperty("window_minutes", out var minutes) || minutes.ValueKind != JsonValueKind.Number ||
            !minutes.TryGetInt32(out var duration) || duration <= 0 ||
            !w.TryGetProperty("resets_at", out var resetAt) || resetAt.ValueKind != JsonValueKind.Number ||
            !resetAt.TryGetInt64(out var reset) || reset <= 0 || reset > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
            return null;
        return new(duration, 100 - used, DateTimeOffset.FromUnixTimeSeconds(reset));
    }

    // Only decode token_count event rows. Skip intervening lines as opaque bytes,
    // including tool arguments, text, messages and images. Never deserialize a rollout.
    private static Sample? FindLastUsage(string path)
    {
        using var file = new FileStream(path, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess);
        const int cap = 1024 * 1024;
        long end = file.Length;
        int count = (int)Math.Min(end, 64 * 1024);
        while (count > 0)
        {
            byte[] buffer = ArrayPool<byte>.Shared.Rent(count);
            try
            {
                file.Position = end - count;
                file.ReadExactly(buffer.AsSpan(0, count));
                var bytes = buffer.AsMemory(0, count);
                var match = "\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\","u8;
                while (bytes.Length > 0)
                {
                    int index = bytes.Span.LastIndexOf(match);
                    if (index < 0) break;
                    int start = bytes.Span[..index].LastIndexOf((byte)'\n') + 1;
                    int length = bytes.Span[start..].IndexOf((byte)'\n');
                    if (length > 0 && length < 16384 && index - start < 128 &&
                        bytes.Span[start..].StartsWith("{\"timestamp\":"u8))
                    {
                        try
                        {
                            using var doc = JsonDocument.Parse(bytes.Slice(start, length));
                            var root = doc.RootElement;
                            if (root.GetProperty("type").GetString() == "event_msg" &&
                                root.GetProperty("timestamp").TryGetDateTimeOffset(out var time) &&
                                root.GetProperty("payload") is var payload &&
                                payload.GetProperty("type").GetString() == "token_count" &&
                                payload.TryGetProperty("rate_limits", out var limits) &&
                                limits.ValueKind == JsonValueKind.Object &&
                                limits.GetProperty("limit_id").GetString() == "codex")
                            {
                                var windows = new List<Window>(2);
                                foreach (var key in new[] { "primary", "secondary" })
                                    if (ParseWindow(limits, key) is { } window) windows.Add(window);
                                if (windows.Count > 0) return new(time, windows.ToArray());
                            }
                        }
                        catch (Exception ex) when (ex is JsonException or InvalidOperationException
                            or KeyNotFoundException or ArgumentOutOfRangeException) { }
                    }
                    bytes = bytes[..start];
                }
            }
            finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
            if (count >= cap || count >= end) break;
            count = (int)Math.Min(end, cap);
        }
        return null;
    }
}
