using System.Buffers;
using System.Globalization;
using System.Text.Json;

namespace Island;

internal readonly record struct CodexQuotaFile(string Thread, string File, long UpdatedMs);

internal sealed class CodexQuota
{
    private sealed record Window(int Minutes, double Remaining, DateTimeOffset Reset)
    {
        public string Percent => Remaining.ToString("0.#", CultureInfo.InvariantCulture) + "%";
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
                return duration + "剩余 " + Percent;
            }
        }
    }
    private sealed record Sample(DateTimeOffset Time, Window[] Windows);
    private sealed record Cached(long Length, DateTime Stamp, DateTime Created, Sample? Value,
        DateTimeOffset? RecheckAt);
    private Dictionary<string, Cached> cache = new(StringComparer.OrdinalIgnoreCase);

    internal DateTimeOffset? PrimaryReset { get; private set; }
    internal DateTimeOffset? WeekReset { get; private set; }
    public void Clear() { cache.Clear(); PrimaryReset=WeekReset=null; }

    internal (string Quota, string Detail, string? WeekQuota) Read(string home, IReadOnlyList<CodexQuotaFile> files,
        DateTimeOffset now, DateTimeOffset? desktopStarted = null)
    {
        PrimaryReset=WeekReset=null;
        Sample? latest = null;
        // A restart clears memory but does not issue a quota event. Reconstruct
        // the last known reading only from this owner's recent, verified files.
        var since = now.AddHours(-24);
        var root = Path.GetFullPath(Path.Combine(home, "sessions")) + Path.DirectorySeparatorChar;
        var checkedFolders = new HashSet<string>(StringComparer.Ordinal);
        bool reset = false;
        // Metadata bounds the two lists independently. Keep only this snapshot's
        // entries so a busy account does not repeatedly evict the whole cache.
        var current = new Dictionary<string, Cached>(files.Count, StringComparer.OrdinalIgnoreCase);
        foreach (var r in files)
        {
            if (r.UpdatedMs < since.ToUnixTimeMilliseconds()) continue;
            try
            {
                var info = SessionFile(root, r, checkedFolders);
                if (info == null) continue;
                cache.TryGetValue(info.FullName, out var entry);
                bool same = entry != null && entry.Created == info.CreationTimeUtc &&
                    info.LastWriteTimeUtc >= entry.Stamp;
                bool append = same && info.Length > entry!.Length;
                bool unchanged = same && info.Length == entry!.Length && info.LastWriteTimeUtc == entry.Stamp;
                bool due = entry?.RecheckAt <= now || entry?.Value?.Time > now.AddSeconds(15);
                if (!unchanged || due)
                {
                    // Never stop at the first tail block with a sample. A single
                    // append may contain a large reply followed by a delayed event.
                    var newest = FindLastUsage(info, append && !due ? entry : null, now, out var recheck);
                    // Retain an already verified sample across append-only growth
                    // (e.g. an image). Truncation and rewrites always start fresh.
                    if ((append || unchanged) && entry?.Value is { } prior &&
                        prior.Time <= now.AddSeconds(15) && prior.Windows.Any(w => w.Reset > now) &&
                        (newest == null || prior.Time > newest.Time || !newest.Windows.Any(w => w.Reset > now)))
                        newest = prior;
                    entry = new(info.Length, info.LastWriteTimeUtc, info.CreationTimeUtc, newest, recheck);
                }
                current[info.FullName] = entry!;
                if (entry!.Value is not { } s || s.Time < since || s.Time > now.AddSeconds(15)) continue;
                if (!s.Windows.Any(w => w.Reset > now)) { reset = true; continue; }
                if (latest == null || latest.Time < s.Time) latest = s;
            }
            catch (Exception) { /* A rotating or unreadable rollout must not break task tracking. */ }
        }
        cache = current;
        if (latest == null)
            return ("额度待更新", reset ? "上次额度已到重置时间，等待 Codex 更新" : "等待 Codex 写入当前账户的额度记录", null);
        // Do not combine percentages from different events or restore a window
        // after its reset. A single valid window still has a useful reading.
        var valid = latest.Windows.Where(w => w.Reset > now).OrderBy(w => w.Minutes).ToArray();
        bool previous = latest.Time < now.AddMinutes(-30) || latest.Time < desktopStarted;
        string Label(Window w) => (previous ? "上次 · " : "") + w.Text;
        // The provider can put either period in either slot. Compact gets
        // exactly one period, and the overview adds the week on its own line.
        var five = valid.FirstOrDefault(w => w.Minutes == 300);
        var week = valid.FirstOrDefault(w => w.Minutes == 10080);
        var first = five ?? week ?? valid.MinBy(w => w.Remaining)!;
        string? extra = five != null && week != null ? Label(week) : null;
        PrimaryReset=first.Reset;
        WeekReset=extra==null?null:week?.Reset;
        var detail = string.Join("\n", valid.Select(w => $"{w.Text} · {w.Reset.LocalDateTime:MM/dd HH:mm} 重置"));
        return (Label(first), detail + (previous
            ? $"\n上次记录 · {latest.Time.LocalDateTime:MM/dd HH:mm} · 等待刷新"
            : $"\n本地记录 · {latest.Time.LocalDateTime:HH:mm}"), extra);
    }

    private static FileInfo? SessionFile(string root, CodexQuotaFile row, HashSet<string> checkedFolders)
    {
        if (!Guid.TryParseExact(row.Thread, "D", out _)) return null;
        var local = row.File.StartsWith(@"\\?\", StringComparison.Ordinal) ? row.File[4..] : row.File;
        var path = Path.GetFullPath(local);
        if (!path.StartsWith(root, StringComparison.OrdinalIgnoreCase)) return null;
        var file = new FileInfo(path);
        if (!file.Name.StartsWith("rollout-", StringComparison.Ordinal) ||
            !file.Name.EndsWith("-" + row.Thread + ".jsonl", StringComparison.OrdinalIgnoreCase)) return null;
        // Same-day rollouts share the directory chain. Check it once per read,
        // never across polls, and only cache a fully validated directory.
        if (file.DirectoryName is not { } folder) return null;
        if (!checkedFolders.Contains(folder))
        {
            for (var parent = file.Directory; parent != null && parent.FullName.Length >= root.Length - 1;
                 parent = parent.Parent)
                if (parent.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
            checkedFolders.Add(folder);
        }
        if (!file.Exists || file.Attributes.HasFlag(FileAttributes.ReparsePoint)) return null;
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
    private static Sample? FindLastUsage(FileInfo info, Cached? append, DateTimeOffset now,
        out DateTimeOffset? recheck)
    {
        const int MaxRow = 16 * 1024, MaxTail = 4 * 1024 * 1024;
        recheck = append?.RecheckAt;
        // Snapshot the same end offset as the cache. The overlap covers a
        // token_count that wasn't terminated by a newline on the last poll.
        long end = info.Length;
        long startAt = Math.Max(0, (append?.Length ?? 0) - MaxRow);
        int count = (int)Math.Min(MaxTail, end - startAt);
        if (count <= 0) return null;
        using var file = new FileStream(info.FullName, FileMode.Open, FileAccess.Read,
            FileShare.ReadWrite | FileShare.Delete, 1, FileOptions.RandomAccess);
        byte[] buffer = ArrayPool<byte>.Shared.Rent(count);
        try
        {
            file.Position = end - count;
            file.ReadExactly(buffer.AsSpan(0, count));
            var bytes = buffer.AsMemory(0, count);
            // When the scan starts inside a row, never parse a JSON-looking
            // suffix embedded in a tool result as an independent event.
            if (end > count)
            {
                int first = bytes.Span.IndexOf((byte)'\n');
                if (first < 0) return null;
                bytes = bytes[(first+1)..];
            }
            Sample? newest = null, expired = null;
            var match = "\"type\":\"event_msg\",\"payload\":{\"type\":\"token_count\","u8;
            var cutoff = now.AddSeconds(15);
            while (!bytes.IsEmpty)
            {
                int index = bytes.Span.LastIndexOf(match);
                if (index < 0) break;
                int start = bytes.Span[..index].LastIndexOf((byte)'\n') + 1;
                var row = bytes[start..];
                bytes = bytes[..start];
                if (index - start >= 128 || !row.Span.StartsWith("{\"timestamp\":"u8)) continue;
                int length = row.Span[..Math.Min(row.Length,MaxRow)].IndexOf((byte)'\n');
                if (length <= 0) continue;
                try
                {
                    using var doc = JsonDocument.Parse(row[..length]);
                    var root = doc.RootElement;
                    if (root.GetProperty("type").GetString() != "event_msg" ||
                        !root.GetProperty("timestamp").TryGetDateTimeOffset(out var time) ||
                        newest != null && time <= newest.Time) continue;
                    var payload = root.GetProperty("payload");
                    if (payload.GetProperty("type").GetString() != "token_count" ||
                        !payload.TryGetProperty("rate_limits", out var limits) ||
                        limits.ValueKind != JsonValueKind.Object ||
                        limits.GetProperty("limit_id").GetString() != "codex") continue;
                    var windows = new List<Window>(2);
                    if (ParseWindow(limits, "primary") is { } first) windows.Add(first);
                    if (ParseWindow(limits, "secondary") is { } second) windows.Add(second);
                    if (windows.Count == 0) continue;
                    if (time > cutoff)
                    {
                        // Don't publish a future balance early. Once it becomes
                        // eligible, recheck even if no writer has touched the file.
                        var eligible = time.AddSeconds(-15);
                        if ((recheck == null || eligible < recheck) && windows.Any(w => w.Reset > eligible))
                            recheck = eligible;
                        continue;
                    }
                    var sample = new Sample(time, windows.ToArray());
                    if (sample.Windows.Any(w => w.Reset > now)) newest = sample;
                    else expired ??= sample;
                }
                catch (Exception ex) when (ex is JsonException or InvalidOperationException
                    or KeyNotFoundException or ArgumentOutOfRangeException or FormatException) { }
            }
            return newest ?? expired;
        }
        finally { ArrayPool<byte>.Shared.Return(buffer, clearArray: true); }
    }
}
