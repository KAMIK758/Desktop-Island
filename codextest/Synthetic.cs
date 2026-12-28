using System.Runtime.InteropServices;
using Island;

internal static class Synthetic
{
    [DllImport("winsqlite3.dll")] static extern int sqlite3_open([MarshalAs(UnmanagedType.LPUTF8Str)] string path, out IntPtr db);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_exec(IntPtr db, [MarshalAs(UnmanagedType.LPUTF8Str)] string sql, IntPtr cb, IntPtr user, IntPtr errMsg);
    [DllImport("winsqlite3.dll")] static extern int sqlite3_close(IntPtr db);

    public static void Check()
    {
        int checkedCount = 0;
        var tmp = Path.Combine(AppContext.BaseDirectory,"测试文件","Codex test # " + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tmp);
        void Sql(string dbFile,string sql)
        {
            if (sqlite3_open(Path.Combine(tmp,dbFile+".sqlite"),out var db)!=0) throw new IOException(dbFile);
            try
            {
                if (sqlite3_exec(db,sql,0,0,0)!=0) throw new InvalidOperationException("sql " + dbFile);
            }
            finally { sqlite3_close(db); }
        }
        void Assert(bool ok, string test)
        {
            if (!ok) throw new InvalidOperationException(test);
            checkedCount++;
        }
        DateTimeOffset now = DateTimeOffset.UtcNow;
        long s = now.ToUnixTimeSeconds(), ms = now.ToUnixTimeMilliseconds();
        string id = Guid.NewGuid().ToString("D");
        var session = Path.Combine(tmp,"sessions","2026","10","10");
        Directory.CreateDirectory(session);
        var file = Path.Combine(session,"rollout-test-"+id+".jsonl");
        var stamp = now.UtcDateTime.ToString("O");
        string Rate(string id="codex", long expiry=0) =>
            System.Text.Json.JsonSerializer.Serialize(new { timestamp=stamp,ordinal=8,type="event_msg",payload=new {type="token_count",
                rate_limits=new {limit_id=id,primary=new {used_percent=24,window_minutes=300,resets_at=expiry!=0?expiry:s+3600},
                secondary=new {used_percent=28,window_minutes=10080,resets_at=expiry!=0?expiry:s+5000} } } }) + "\n";
        File.WriteAllText(file, Rate() + new string('x',86000) + "\n" + Rate("different"));
        Sql("state_5",$"""
            CREATE TABLE threads (id, name, rollout_path, updated_at_ms, creator_account_id, creator_user_id, archived, source, thread_source, originator, attached_thread_parent_id);
            INSERT INTO threads VALUES ('{id}','任务甲','{file.Replace("'","''")}',{ms},'A','B',0,'vscode','user','Codex Desktop',null),
              ('2','不匹配','',{ms},'C','D',0,'vscode','user','Codex Desktop',null),
              ('3','不匹配','',{ms},'A','B',0,'vscode','user','codex_work_desktop',null),
              ('4','不匹配','',{ms},'A','B',0,'vscode','subagent','Codex Desktop',null),
              ('5','不匹配','',{ms},'A','B',0,'vscode','voice_chat','Codex Desktop',null),
              ('6','不匹配','',{ms},'A','B',1,'vscode','user','Codex Desktop',null),
              ('7','不匹配','',{ms},'A','B',0,'vscode','user','Codex Desktop','attached');
            """);
        Sql(".codex-global-state","""
            CREATE TABLE settings (scope, key, value);
            INSERT INTO settings VALUES ('global','electron-renderer-content-owner','"current"'),
              ('electron-owner-atoms:current','settings-workspace-owner-v1','{"[\"A\",\"B\",\"local\"]":{}}'),
              ('electron-owner-atoms:other','settings-workspace-owner-v1','{"[\"C\",\"D\",\"local\"]":{}}');
            """);
        Sql("thread_history_1",$"""
            CREATE TABLE thread_turns (thread_id, turn_id, rollout_ordinal,status, started_at, completed_at, error_json, final_agent_item_id);
            CREATE TABLE thread_items (thread_id, turn_id, item_id, item_type, item_json, rollout_ordinal);
            INSERT INTO thread_turns VALUES ('{id}','u',2,'inProgress',{s-20},null,null,null);
            INSERT INTO thread_items VALUES ('{id}','u','first','commandExecution','null',0);
            """);
        Sql("goals_1","CREATE TABLE thread_goals(thread_id,goal_id,status,updated_at_ms)");
        Sql("queue_1","CREATE TABLE queued_items(thread_id)");

        var snap = CodexMetadata.Read(tmp,now);
        Assert(snap.Rows.Count == 1 && snap.Rows[0].Name=="任务甲", "filter identity, source, archived and role");
        var quota = new CodexQuota();
        var q = quota.Read(tmp,snap.Rows,now);
        Assert(q.Quota=="本周剩余 72%" && q.Detail.Contains("5 小时剩余 76%") && q.Detail.Contains("重置"),"multiple quota windows and long ignored data");
        Assert(quota.Read(tmp,snap.Rows,now.AddMinutes(31)).Quota=="额度暂不可用","stale");
        File.WriteAllText(file,Rate("codex",s-10));
        Assert(quota.Read(tmp,snap.Rows,now).Quota=="额度暂不可用","expired");
        File.WriteAllText(file,Rate("other"));
        Assert(quota.Read(tmp,snap.Rows,now).Quota=="额度暂不可用","unrelated quota");
        File.WriteAllText(file,Rate());
        var start = now.AddHours(-1);
        using var app = new CodexSource(tmp);
        int done=0, replied=0;
        app.Completed += _ => done++;
        app.Replied += _ => replied++;
        Assert(!app.Read(null,now).Running,"process absent");
        var active = app.Read(start,now);
        Assert(active.Connected && active.Titles.Length==1 && active.Status=="正在执行" && active.Quota.Contains("72%"),"live task");
        Sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{id}}','u','prompt','agentMessage','{"phase":"final_answer","questions":[{}]}',1);
            """);
        Assert(app.Read(start,now).Status=="等待响应","structured prompt");
        Sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{id}}','u','input','userMessage','{}',2);
            """);
        Assert(app.Read(start,now).Status=="正在执行","resume");
        Sql("thread_history_1",$$"""
            UPDATE thread_turns SET status='completed',completed_at={{s}},final_agent_item_id='final';
            INSERT INTO thread_items VALUES ('{{id}}','u','final','agentMessage','{"phase":"final_answer","questions":null}',3);
            """);
        app.Read(start,now.AddSeconds(1)); app.Read(start,now.AddSeconds(5)); app.Read(start,now.AddSeconds(9));
        Assert(replied==1 && done==0,"normal turn only replied once");
        Sql(".codex-global-state","UPDATE settings SET value='\"other\"' WHERE scope='global';");
        var other = app.Read(start,now);
        Assert(!other.Quota.Contains("%") && !other.Titles.Contains("任务甲"),"identity change drops cache");
        Sql(".codex-global-state","UPDATE settings SET value='\"missing\"' WHERE scope='global';");
        var invalid = app.Read(start,now);
        Assert(!invalid.Connected && invalid.Running && invalid.Titles.Length==0,"missing identity");
        var tracker = new CodexTracker();
        var row = snap.Rows[0] with { Work=true };
        var ended = row with { State="completed",Answered=true,Ended=s };
        CodexTracker.Result Observe(CodexTaskRow r,int t=0)=>tracker.Observe([r],start,now.AddSeconds(t));
        Assert(Observe(ended).Events.Count==0,"no startup replay");
        foreach (var skip in new[] {
          ended with { State="interrupted" }, ended with { State="failed" }, ended with { State="canceled" },
          ended with { Waiting=true }, ended with { Queued=true }, ended with { Answered=false },
          ended with { Turn="other" }, ended with { Work=false }, ended with { GoalId="g",GoalState="paused" } })
        {
            tracker.Clear(); Observe(row); Observe(skip,1);
            Assert(Observe(skip,4).Events.Count==0,"no unsupported completion");
        }
        var goal = row with { GoalId="g",GoalState="active",GoalUpdatedMs=ms };
        var completed = ended with { GoalId="g", GoalState="complete", GoalUpdatedMs=ms };
        tracker.Clear(); Observe(goal); Observe(goal with { GoalState="complete" },1); Observe(completed,2);
        Assert(Observe(completed,5).Events.Single().GoalFinished && Observe(completed,9).Events.Count==0,"goal transition once");
        tracker.Clear(); Observe(goal); Observe(ended with { GoalId="g", GoalState="active" },1); Observe(completed,3);
        Assert(Observe(completed,6).Events.Single().GoalFinished,"delayed goal signal");
        tracker.Clear(); Observe(goal); tracker.Clear();
        Assert(Observe(completed,4).Events.Count==0,"lost metadata");
        Assert(Observe(row with { UpdatedMs=ms-20*60000 }).Status=="状态待确认","old inProgress stale");
        Assert(Observe(row with { UpdatedMs=ms-7200000 }).Titles.Length==0,"old process");
        Console.WriteLine($"{checkedCount} synthetic checks passed");
    }
}
