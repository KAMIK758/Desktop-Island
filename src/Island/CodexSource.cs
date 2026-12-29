using System.Diagnostics;

namespace Island;

internal sealed record CodexActivity(string Status,DateTimeOffset? Started);
internal sealed record CodexState(bool Running, string Quota, string QuotaDetail, string Status,
                                  string[] Titles, bool Connected)
{
    // Per-connection marker only. Never send identity data to the UI.
    internal object? Scope { get; init; }
    internal const string InputStatus="等待你操作";
    internal string? WeekQuota { get; init; }
    internal DateTimeOffset? QuotaReset { get; init; }
    internal DateTimeOffset? WeekReset { get; init; }
    internal CodexActivity[] Activities { get; init; }=[];
    internal int PromptCount=>Activities.Count(t=>t.Status==InputStatus);
    internal int Executing=>Activities.Count(t=>t.Status=="正在执行");
    public bool Working=>Running&&Connected&&Status=="正在执行"&&Titles.Length>0;
    public bool NeedsInput=>Running&&Connected&&Status==InputStatus&&Titles.Length>0;
}

/// <summary>
/// Observes the local Windows desktop app. No new Codex server, hooks, thread control, auth files
/// or network requests. Treat the local metadata schema as optional and fail closed on mismatch.
/// </summary>
internal sealed class CodexSource : IDisposable
{
    public event Action<CodexState>? Changed;
    public event Action<string>? Completed;

    private readonly CancellationTokenSource stop = new();
    private readonly CodexTracker tracker = new();
    private readonly CodexQuota quotas = new();
    private readonly string home;
    private Process? desktop;
    private DateTimeOffset? session;
    private string? owner;
    private object? scope;
    internal object? CurrentScope => Volatile.Read(ref scope);
    private CodexState? last;
    private int started;
    private long suppressThrough;
    private static readonly CodexState Absent = new(false, "额度暂不可用", "", "", [], false);
    private static readonly CodexState Unknown = new(true, "额度暂不可用", "未能确认本机 Codex 状态或当前账户", "状态待确认", [], false);

    public CodexSource() : this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex")) { }
    internal CodexSource(string home) { this.home = home; }

    public void Start()
    {
        if (Interlocked.Exchange(ref started, 1) != 0) return;
        _ = Task.Run(RunAsync);
    }

    // A completion waits briefly for possible continuations. If quiet mode ends
    // during this delay, compare its real finish time, not the delivery time.
    public void SetQuiet(bool quiet)
    {
        if (quiet) Interlocked.Exchange(ref suppressThrough, long.MaxValue);
        else Interlocked.CompareExchange(ref suppressThrough, DateTimeOffset.UtcNow.ToUnixTimeSeconds(), long.MaxValue);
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
                Publish(current);
                await Task.Delay(current.Titles.Length > 0 ? 1200 : 2250, stop.Token).ConfigureAwait(false);
            }
        }
        catch (OperationCanceledException) when (stop.IsCancellationRequested) { }
        finally { desktop?.Dispose(); }
    }

    private void Publish(CodexState current)
    {
        if (last == null || !ReferenceEquals(last.Scope, current.Scope) || last.Running != current.Running || last.Quota != current.Quota || last.WeekQuota != current.WeekQuota ||
            last.QuotaDetail != current.QuotaDetail || last.Status != current.Status ||
            last.QuotaReset != current.QuotaReset || last.WeekReset != current.WeekReset ||
            !last.Activities.SequenceEqual(current.Activities) || last.Connected != current.Connected || !last.Titles.SequenceEqual(current.Titles))
        {
            last = current;
            Changed?.Invoke(current);
        }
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
            DateTime bestStart = DateTime.MaxValue;
            bool bestVisible = false;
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
                    // With all windows hidden in the tray, the oldest desktop process
                    // is the host. Renderer processes can start mid-task and be recycled.
                    var start = p.StartTime;
                    if (desktop == null || (visible != bestVisible ? visible : start < bestStart))
                    {
                        desktop?.Dispose();
                        desktop = p;
                        bestStart = start;
                        bestVisible = visible;
                    }
                }
                catch (Exception) { /* A renderer may have exited. */ }
                finally { if (!ReferenceEquals(p, desktop)) p.Dispose(); }
            }
            if (desktop != null) return bestStart;
        }
        return null;
    }

    private void Reset()
    {
        Volatile.Write(ref scope, null);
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
                Volatile.Write(ref scope, new object());
            }
            var (quota, detail, week) = quotas.Read(home, snapshot.QuotaFiles, now, desktopStarted);
            var result = tracker.Observe(snapshot.Rows, desktopStarted.Value, now);
            if (!stop.IsCancellationRequested)
            {
                foreach (var e in result.Events)
                {
                    if (e.Ended <= Interlocked.Read(ref suppressThrough)) continue;
                    Completed?.Invoke(e.Name);
                }
            }
            return new(true, quota, detail, result.Status, result.Titles, true) {
                Scope=CurrentScope,WeekQuota=week,QuotaReset=quotas.PrimaryReset,WeekReset=quotas.WeekReset,Activities=result.Activities
            };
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
    string Thread, string Name, long UpdatedMs, string Turn, string State,
    long Started, long Ended, bool Answered, bool Waiting, bool Queued,
    string GoalId, string GoalState, long GoalUpdatedMs);

internal sealed class CodexTracker
{
    internal sealed record Notice(string Name, long Ended);
    internal sealed record Result(string Status, string[] Titles, List<Notice> Events, CodexActivity[] Activities);
    private sealed record Seen(string Turn, long SettlingSince = 0);
    private Dictionary<string, Seen> active = new();
    private readonly Dictionary<(string Thread, string Turn), long> delivered = new();
    private readonly Dictionary<string, string> previousTurns = new();
    private long? previousPollMs;
    public void Clear() { active.Clear(); delivered.Clear(); previousTurns.Clear(); previousPollMs = null; }

    // A short text turn can start and end between normal reads. Require two
    // adjacent snapshots from the same desktop and account. The first snapshot
    // after startup, a read failure or a long gap never replays old answers.
    private bool NewBetweenPolls(CodexTaskRow row, long nowMs)
    {
        if (previousPollMs is not long last || nowMs - last is <= 0 or > 5000 ||
            row.Turn.Length == 0 || row.UpdatedMs < last || row.Started < last / 1000) return false;
        bool known = previousTurns.TryGetValue(row.Thread, out var prior);
        if (known && prior == row.Turn) return false;
        // Turn timestamps have second precision. For an unknown thread in
        // the boundary second, only a later end time proves new activity.
        return known || row.Ended > last / 1000;
    }

    public Result Observe(IReadOnlyList<CodexTaskRow> rows, DateTimeOffset desktopStarted, DateTimeOffset now)
    {
        var next = new Dictionary<string, Seen>();
        var notices = new List<Notice>();
        var prompts = new List<CodexTaskRow>();
        var running = new List<CodexTaskRow>();
        var waiting = new List<CodexTaskRow>();
        var queued = new List<CodexTaskRow>();
        var unknown = new List<CodexTaskRow>();
        long nowMs = now.ToUnixTimeMilliseconds();
        foreach (var item in delivered.Where(pair => pair.Value < nowMs).ToArray())
            delivered.Remove(item.Key);
        foreach (var r in rows)
        {
            // Old inProgress rows can outlive a crashed desktop app.
            if (r.UpdatedMs < desktopStarted.ToUnixTimeMilliseconds() - 3000) continue;
            if (delivered.ContainsKey((r.Thread, r.Turn)) ||
                r.State is "failed" or "interrupted" or "cancelled" or "canceled")
            {
                // A later queued request may already exist even though the most
                // recent recorded turn is terminal. Do not resurrect its prompt.
                if (r.Queued) queued.Add(r);
                continue;
            }
            var goalDone = r.GoalState is "complete" or "completed";
            var currentGoal = r.GoalId != "" && (!goalDone || r.GoalUpdatedMs >= r.Started * 1000);
            bool stale = nowMs - r.UpdatedMs > 15 * 60_000 || nowMs < r.UpdatedMs - 30_000;
            bool observed = active.TryGetValue(r.Thread, out var seen) && seen.Turn == r.Turn;
            // Only explicit pending requests are actionable. Most desktop versions
            // persist structured questions, but not live app-server approval flags.
            // Never infer a permission request from command duration or a paused goal.
            bool prompt = r.State == "inProgress" && r.Waiting ||
                          r.State is "waitingOnApproval" or "waitingOnUserInput";
            if (prompt && r.Turn.Length > 0 && !(currentGoal && goalDone))
            {
                if (!stale)
                {
                    prompts.Add(r);
                    // A user can answer and the same turn can finish between two
                    // reads. Keep the observation even if there is no resumed poll.
                    next[r.Thread] = new(r.Turn);
                }
                continue;
            }
            if (r.Waiting || r.GoalState is "paused" or "blocked" or "budgetLimited" or "budget_limited")
            {
                if (!stale) waiting.Add(r);
                continue;
            }
            if (r.State == "inProgress")
            {
                if (stale || r.Turn.Length == 0) { unknown.Add(r); continue; }
                running.Add(r);
                next[r.Thread] = new(r.Turn);
                continue;
            }
            if (r.Queued)
            {
                queued.Add(r);
                continue;
            }
            if (r.State != "completed" || !r.Answered || r.Ended <= 0 || r.Ended < r.Started ||
                stale || r.Ended > now.ToUnixTimeSeconds() + 2 || now.ToUnixTimeSeconds() - r.Ended > 45)
            {
                if (r.State != "completed" && !stale)
                    unknown.Add(r);
                continue;
            }
            // A final answer closes the turn regardless of tool use or goal
            // bookkeeping. A continuation must still be able to cancel it.
            if (!observed && !NewBetweenPolls(r, nowMs)) continue;
            if (!observed || seen!.SettlingSince == 0)
            {
                next[r.Thread] = new(r.Turn, nowMs);
                continue;
            }
            if (nowMs - seen.SettlingSince < 2000)
            {
                next[r.Thread] = seen;
                continue;
            }
            delivered[(r.Thread, r.Turn)] = nowMs + 60_000;
            notices.Add(new(r.Name, r.Ended));
        }
        active = next;
        previousTurns.Clear();
        foreach (var row in rows) previousTurns[row.Thread] = row.Turn;
        previousPollMs = nowMs;
        var activities = new List<CodexActivity>();
        var labels = new List<string>();
        void Append(IEnumerable<CodexTaskRow> items,string state,bool timed=false){
            foreach(var item in items){
                DateTimeOffset? began=timed&&item.Started>0&&item.Started<=now.ToUnixTimeSeconds()?
                    DateTimeOffset.FromUnixTimeSeconds(item.Started):null;
                activities.Add(new(state,began));
                labels.Add(item.Name);
            }
        }
        Append(prompts,CodexState.InputStatus,true);
        Append(running,"正在执行",true);
        Append(waiting,"等待响应");
        Append(queued,"排队中");
        Append(unknown,"状态待确认");
        var status = prompts.Count > 0 ? CodexState.InputStatus :
            running.Count > 0 ? "正在执行" : waiting.Count > 0 ? "等待响应" :
            queued.Count > 0 ? "排队中" : unknown.Count > 0 ? "状态待确认" : "暂无任务";
        return new(status, labels.ToArray(), notices, activities.ToArray());
    }
}
