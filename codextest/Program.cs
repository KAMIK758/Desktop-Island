using System.Diagnostics;
using Island;
var now = DateTimeOffset.UtcNow;
var home = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".codex");
if (args.Contains("live"))
{
    using var source = new CodexSource();
    var signal = new TaskCompletionSource<CodexState>(TaskCreationOptions.RunContinuationsAsynchronously);
    source.Changed += state => signal.TrySetResult(state);
    source.Start();
    var state = await signal.Task.WaitAsync(TimeSpan.FromSeconds(10));
    Console.WriteLine($"desktop={state.Running} connected={state.Connected} titles={state.Titles.Length} name={state.Titles.Any(t=>t!="Codex 任务")} status={state.Status} quota={state.Quota.Contains('%')} reset={state.QuotaDetail.Contains("重置")}");
    return;
}
if (!args.Contains("profile")) { Synthetic.Check(); return; }
var snap = CodexMetadata.Read(home, now);
Console.WriteLine($"snapshot rows={snap.Rows.Count} active={snap.Rows.Count(x=>x.State=="inProgress")}");
using var app = new CodexSource();
var state1 = app.Read(now.AddDays(-1), now);
Console.WriteLine($"connected={state1.Connected} titles={state1.Titles.Length} status={state1.Status} quota={state1.Quota.Contains('%')} reset={state1.QuotaDetail.Contains("重置")}");
var cpu = Process.GetCurrentProcess().TotalProcessorTime;
var tick = Stopwatch.StartNew();
for (int i=0; i<100; i++) app.Read(now.AddDays(-1), now);
Console.WriteLine($"100 loops elapsed_ms={tick.ElapsedMilliseconds} cpu_ms={(Process.GetCurrentProcess().TotalProcessorTime-cpu).TotalMilliseconds}");
