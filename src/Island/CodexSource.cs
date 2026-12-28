using System.Diagnostics;

namespace Island;

internal sealed record CodexState(bool Running, string Quota, string QuotaDetail, string Status,
                                  string[] Titles, bool Connected);

/// <summary>
/// Observes the local Windows desktop app. No new Codex server, hooks, thread control, auth files
/// or network requests. Treat the local metadata schema as optional and fail closed on mismatch.
/// </summary>
internal sealed class CodexSource : IDisposable
{
    public event Action<CodexState>? Changed;
    public event Action<string>? Completed;
    public event Action<string>? Replied;

    private readonly CancellationTokenSource stop = new();
    private readonly CodexTracker tracker = new();
    private readonly CodexQuota quotas = new();
    private readonly string home;
    private Process? desktop;
    private DateTimeOffset? session;
    private string? owner;
    private CodexState? last;
    private int started;
    private static readonly CodexState Absent = new(false, "额度暂不可用", "", "", [], false);
    private static readonly CodexState Unknown = new(true, "额度暂不可用", "未能确认本机 Codex 状态或当前账户", "状态待确认", [], false);

    public CodexSource() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex")) { }
    internal CodexSource(string home) { this.home = home; }

    public void Start()
    {
        if (Interlocked.Exchange(ref started, 1) != 0) return;
        _ = Task.Run(RunAsync);
    }

    private async Task RunAsync()
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                CodexState current;
                try { current = Read(DesktopStarted(), DateTimeOffset.UtcNow); }
                catch
                {
                    Reset();
                    current = Unknown;
                }
                if (stop.IsCancellationRequested) break;
                if (last == null || last.Running != current.Running || last.Quota != current.Quota ||
                    last.QuotaDetail != current.QuotaDetail || last.Status != current.Status ||
                    last.Connected != current.Connected || !last.Titles.SequenceEqual(current.Titles))
                {
                    last = current;
                    Changed?.Invoke(current);
                }
                await Task.Delay(current.Titles.Length > 0 ? 1200 : 2250, stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally { desktop?.Dispose(); }
    }

    private DateTimeOffset? DesktopStarted()
    {
        // Prefer the actual main process. Minimized or tray-hidden windows still count as running.
        if (desktop != null)
        {
            try { if (!desktop.HasExited) return desktop.StartTime; }
            catch (Exception) { }
            desktop.Dispose();
            desktop = null;
        }
        using var self = Process.GetCurrentProcess();
        var mySession = self.SessionId;
        foreach (var name in new[] { "ChatGPT", "Codex" })
        {
            foreach (var p in Process.GetProcessesByName(name))
            {
                try
                {
                    if (p.SessionId != mySession) continue;
                    var path = p.MainModule?.FileName;
                    if (string.IsNullOrWhiteSpace(path) ||
                        path.Contains(@"\resources\", StringComparison.OrdinalIgnoreCase)) continue;
                    bool appPackage = path.Contains(@"\WindowsApps\OpenAI.Codex_", StringComparison.OrdinalIgnoreCase) ||
                                      path.Contains(@"\WindowsApps\OpenAI.ChatGPT", StringComparison.OrdinalIgnoreCase);
                    bool visible = p.MainWindowHandle != IntPtr.Zero;
                    if (!appPackage && (!visible || name == "Codex" &&
                        !path.EndsWith(@"\app\Codex.exe", StringComparison.OrdinalIgnoreCase))) continue;
                    if (desktop == null || visible)
                    {
                        desktop?.Dispose();
                        desktop = p;
                    }
                }
                catch (Exception) { /* A renderer may have exited. */ }
                finally { if (!ReferenceEquals(p, desktop)) p.Dispose(); }
            }
            if (desktop != null) return desktop.StartTime;
        }
        return null;
    }

    private void Reset()
    {
        tracker.Clear();
        quotas.Clear();
        owner = null;
    }

    internal CodexState Read(DateTimeOffset? desktopStarted, DateTimeOffset now)
    {
        if (session != desktopStarted)
        {
            Reset();
            session = desktopStarted;
        }
        if (desktopStarted == null) return Absent;
        try
        {
            var snapshot = CodexMetadata.Read(home, now);
            if (snapshot.Owner != owner)
            {
                Reset();
                owner = snapshot.Owner;
            }
            var (quota, detail) = quotas.Read(home, snapshot.Rows, now);
            var result = tracker.Observe(snapshot.Rows, desktopStarted.Value, now);
            if (!stop.IsCancellationRequested)
            {
                foreach (var e in result.Events)
                    if (e.GoalFinished) Completed?.Invoke(e.Name);
                    else Replied?.Invoke(e.Name);
            }
            return new(true, quota, detail, result.Status, result.Titles, true);
        }
        catch
        {
            // Identity, metadata or schema lost. Never reuse old names or infer success.
            Reset();
            return Unknown;
        }
    }

    public void Dispose() { stop.Cancel(); }
}

internal sealed record CodexTaskRow(
    string Thread, string Name, string File, long UpdatedMs, string Turn, string State,
    long Started, long Ended, bool Answered, bool Waiting, bool Work, bool Queued,
    string GoalId, string GoalState, long GoalUpdatedMs);

internal sealed class CodexTracker
{
    internal sealed record Notice(string Name, bool GoalFinished);
    internal sealed record Result(string Status, string[] Titles, List<Notice> Events);
    private sealed record Seen(string Turn, string Goal, long SettlingSince = 0);
    private Dictionary<string, Seen> active = new();
    public void Clear() => active.Clear();

    public Result Observe(IReadOnlyList<CodexTaskRow> rows, DateTimeOffset desktopStarted, DateTimeOffset now)
    {
        var next = new Dictionary<string, Seen>();
        var notices = new List<Notice>();
        var running = new List<string>();
        var waiting = new List<string>();
        var queued = new List<string>();
        var unknown = new List<string>();
        long nowMs = now.ToUnixTimeMilliseconds();
        foreach (var r in rows)
        {
            // Old inProgress rows can outlive a crashed desktop app.
            if (r.UpdatedMs < desktopStarted.ToUnixTimeMilliseconds() - 3000) continue;
            var goalDone = r.GoalState is "complete" or "completed";
            var currentGoal = r.GoalId != "" && (!goalDone || r.GoalUpdatedMs >= r.Started * 1000);
            bool stale = nowMs - r.UpdatedMs > 15 * 60_000 || nowMs < r.UpdatedMs - 30_000;
            bool observed = active.TryGetValue(r.Thread, out var seen) && seen.Turn == r.Turn;
            bool waitingForInput = r.Waiting || r.GoalState is "paused" or "blocked" or "budgetLimited" or "budget_limited";
            if (waitingForInput)
            {
                if (!stale) waiting.Add(r.Name);
                continue;
            }
            if (r.State == "inProgress")
            {
                if (stale || r.Turn.Length == 0) { unknown.Add(r.Name); continue; }
                running.Add(r.Name);
                next[r.Thread] = new(r.Turn, currentGoal && !goalDone ? r.GoalId :
                    observed ? seen!.Goal : "");
                continue;
            }
            if (r.Queued)
            {
                queued.Add(r.Name);
                continue;
            }
            if (currentGoal && !goalDone && !stale && r.State == "completed")
            {
                // The last turn finished but the parent goal is still outstanding.
                waiting.Add(r.Name);
                if (observed && seen!.Goal == r.GoalId && Math.Abs(now.ToUnixTimeSeconds() - r.Ended) <= 45)
                    next[r.Thread] = seen;
                continue;
            }
            if (r.State != "completed" || !r.Answered || r.Ended <= 0 || r.Ended < r.Started ||
                stale || !observed || Math.Abs(now.ToUnixTimeSeconds() - r.Ended) > 45)
            {
                if (r.State is not ("completed" or "failed" or "interrupted" or "cancelled" or "canceled") && !stale)
                    unknown.Add(r.Name);
                continue;
            }
            bool finished = currentGoal && goalDone && seen!.Goal == r.GoalId;
            // Ordinary turn/completed only proves that a reply arrived. A separate goal
            // transition is needed to claim task completion. Suppress user questions,
            // queue continuations, canceled turns, and work already complete on launch.
            if (!finished && (currentGoal || seen!.Goal != "" || !r.Work)) continue;
            if (seen!.SettlingSince == 0 || nowMs - seen.SettlingSince < 2000)
            {
                next[r.Thread] = seen with { SettlingSince = seen.SettlingSince == 0 ? nowMs : seen.SettlingSince };
                continue;
            }
            notices.Add(new(r.Name, finished));
        }
        active = next;
        var titles = running.Concat(waiting).Concat(queued).Concat(unknown).ToArray();
        var status = running.Count > 0 ? "正在执行" : waiting.Count > 0 ? "等待响应" :
            queued.Count > 0 ? "排队中" : unknown.Count > 0 ? "状态待确认" : "暂无任务";
        return new(status, titles, notices);
    }
}
