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
        FixtureClock.WriteAllText(file, Rate() + new string('x',86000) + "\n" + Rate("different"));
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
        var q = quota.Read(tmp,snap.QuotaFiles,now);
        const string fiveOnly="5 小时剩余 76%";
        Assert(q.WeekQuota=="本周剩余 72%","overview attaches weekly balance");
        Assert(quota.Read(tmp,snap.QuotaFiles,now.AddSeconds(3600)) is {Quota:"上次 · 本周剩余 72%",WeekQuota:null},
            "after five-hour reset week takes over without a duplicate row");
        Assert(q.Quota==fiveOnly && q.Detail.Contains("5 小时剩余 76%") && q.Detail.Contains("本周剩余 72%") &&
            q.Detail.Split("重置").Length==3,"compact gives five hours priority even if the week has less left");
        FixtureClock.AppendAllText(file,new string('x',1100000)+"\n");
        Assert(quota.Read(tmp,snap.QuotaFiles,now).Quota==fiveOnly,"known valid sample survives a large appended tool result");
        Assert(new CodexQuota().Read(tmp,snap.QuotaFiles,now).Quota==fiveOnly,"cold start after a large appended tool result");
        FixtureClock.WriteAllText(file,Rate().Replace("\"used_percent\":24","\"used_percent\":null"));
        Assert(quota.Read(tmp,snap.QuotaFiles,now).Quota=="本周剩余 72%","malformed primary does not discard valid secondary");
        Assert(quota.Read(tmp,snap.QuotaFiles,now.AddMinutes(31)).Quota=="上次 · 本周剩余 72%","old sample clearly marked");
        Assert(quota.Read(tmp,snap.QuotaFiles,now.AddSeconds(5000)).Quota=="额度待更新","never carry across reset");
        FixtureClock.WriteAllText(file,Rate("codex",s-10));
        Assert(quota.Read(tmp,snap.QuotaFiles,now).Quota=="额度待更新","expired");
        FixtureClock.WriteAllText(file,Rate("other"));
        Assert(quota.Read(tmp,snap.QuotaFiles,now).Quota=="额度待更新","unrelated quota");
        string Update(string line,DateTimeOffset date)=>line.Replace(stamp,date.UtcDateTime.ToString("O"));
        FixtureClock.WriteAllText(file,Rate().Replace("\"used_percent\":28","\"used_percent\":null"));
        Assert(quota.Read(tmp,snap.QuotaFiles,now) is {Quota:"5 小时剩余 76%",WeekQuota:null},"five-hour only");
        FixtureClock.WriteAllText(file,Rate().Replace("\"used_percent\":24","\"used_percent\":100").Replace("\"used_percent\":28","\"used_percent\":0"));
        Assert(quota.Read(tmp,snap.QuotaFiles,now).Quota=="5 小时剩余 0%","zero is a valid amount");
        FixtureClock.WriteAllText(file,Rate().Replace("\"window_minutes\":300","\"window_minutes\":10080").Replace("\"window_minutes\":10080,\"resets_at\":"+(s+5000),"\"window_minutes\":300,\"resets_at\":"+(s+5000)));
        Assert(quota.Read(tmp,snap.QuotaFiles,now) is {Quota:"5 小时剩余 72%",WeekQuota:"本周剩余 76%"},"order determined by window length");
        var overnight=now.AddHours(-11);
        var weekly=Update(Rate().Replace((s+3600).ToString(),(s-50).ToString()),overnight);
        FixtureClock.WriteAllText(file,weekly);
        var former=snap.QuotaFiles[0] with { UpdatedMs=overnight.ToUnixTimeMilliseconds() };
        var cached=new CodexQuota().Read(tmp,[former],now);
        Assert(cached.Quota=="上次 · 本周剩余 72%" && !cached.Detail.Contains("5 小时") &&
            cached.Detail.Contains(overnight.LocalDateTime.ToString("MM/dd HH:mm")) && cached.Detail.Contains("等待"),
            "overnight restart keeps only the valid period with time");
        FixtureClock.WriteAllText(file,Update(Rate("codex",s+10000),now.AddMinutes(-50)));
        Assert(quota.Read(tmp,snap.QuotaFiles,now) is {Quota:"上次 · 5 小时剩余 76%",WeekQuota:"上次 · 本周剩余 72%"},"both historical labels");
        FixtureClock.WriteAllText(file,Update(Rate(),now.AddDays(-2)));
        Assert(!quota.Read(tmp,snap.QuotaFiles,now).Quota.Contains('%'),"no sample older than a day even in recently opened thread");
        FixtureClock.WriteAllText(file,Update(Rate(),now.AddMinutes(-8)));
        using(var restart=new CodexSource(tmp)){
            var boot=now.AddMinutes(-2);
            Assert(restart.Read(boot,now).Quota.StartsWith("上次 · "),"pre-launch snapshot not advertised as current");
            Assert(!restart.Read(null,now).Running,"desktop exited");
            Assert(restart.Read(boot.AddMinutes(1),now).Quota.StartsWith("上次 · "),"new desktop process recovers last valid sample");
            FixtureClock.AppendAllText(file,Rate().Replace("\"used_percent\":24","\"used_percent\":31"));
            Assert(restart.Read(boot.AddMinutes(1),now).Quota=="5 小时剩余 69%","fresh record supersedes snapshot immediately");
        }
        FixtureClock.WriteAllText(file,Rate());
        var start = now.AddHours(-1);
        using var app = new CodexSource(tmp);
        int done=0;
        app.Completed += _ => done++;
        Assert(!app.Read(null,now).Running,"process absent");
        var active = app.Read(start,now);
        Assert(active.QuotaReset?.ToUnixTimeSeconds()==s+3600&&active.WeekReset?.ToUnixTimeSeconds()==s+5000,"two absolute reset clocks routed to UI");
        Assert(active.Activities.Length==1&&active.Activities[0].Started?.ToUnixTimeSeconds()==snap.Rows[0].Started,"elapsed time starts at observed turn");
        Assert(active.Connected && active.Titles.Length==1 && active.Status=="正在执行" && active.Quota==fiveOnly &&
            active.WeekQuota=="本周剩余 72%","live task with both periods");
        Sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{id}}','u','prompt','agentMessage','{"phase":"final_answer","questions":[{}]}',1);
            """);
        var prompt=app.Read(start,now);
        Assert(prompt.Status=="等待你操作" && prompt.NeedsInput && !prompt.Working,"structured prompt");
        Assert(!(prompt with {Running=false}).NeedsInput && !(prompt with {Connected=false}).NeedsInput &&
               !(prompt with {Titles=[]}).NeedsInput, "require running, connected and identified turn");
        Sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{id}}','u','progress','agentMessage','{"phase":"commentary","questions":[]}',2),
                ('{{id}}','u','during','commandExecution','{"status":"inProgress"}',3);
            """);
        Assert(app.Read(start,now.AddSeconds(1)).NeedsInput,"async question survives intervening work and commentary");
        Sql("thread_history_1","UPDATE thread_turns SET status='interrupted'");
        Assert(!app.Read(start,now).NeedsInput,"interrupted prompt cleared");
        Sql("thread_history_1","UPDATE thread_turns SET status='inProgress',error_json='{}'");
        Assert(!app.Read(start,now).NeedsInput,"errored prompt cleared");
        Sql("thread_history_1","UPDATE thread_turns SET status='completed',error_json=null,final_agent_item_id='prompt'");
        var closed=app.Read(start,now);
        Assert(!closed.NeedsInput && !closed.Working && closed.Status=="等待响应" && done==0,
            "closed turn no longer actionable and not a completion");
        Sql("thread_history_1","UPDATE thread_turns SET status='inProgress',final_agent_item_id=null");
        Sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{id}}','u','input','userMessage','{}',4),
                ('{{id}}','u','continued','agentMessage','{"questions":null}',5);
            """);
        var resumed=app.Read(start,now);
        Assert(resumed.Working && !resumed.NeedsInput,"resume after input without relighting on progress");
        Sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{id}}','u','prompt2','agentMessage','{"questions":[{},{}]}',6);
            """);
        Assert(app.Read(start,now).NeedsInput,"new prompt in same turn");
        Sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{id}}','u','input2','userMessage','{}',7);
            """);
        Assert(!app.Read(start,now).NeedsInput,"second prompt cleared");
        Sql("thread_history_1",$$"""
            UPDATE thread_turns SET status='completed',completed_at={{s}},final_agent_item_id='final';
            INSERT INTO thread_items VALUES ('{{id}}','u','final','agentMessage','{"phase":"final_answer","questions":null}',8);
            """);
        app.Read(start,now.AddSeconds(1)); app.Read(start,now.AddSeconds(5)); app.Read(start,now.AddSeconds(9));
        Assert(done==1,"ordinary work must emit one task completion");
        Sql("thread_history_1","UPDATE thread_turns SET turn_id='v',status='inProgress',completed_at=null,final_agent_item_id=null; UPDATE thread_items SET turn_id='v';");
        app.SetQuiet(true);
        app.Read(start,now);
        Sql("thread_history_1",$"UPDATE thread_turns SET status='completed',completed_at={s},final_agent_item_id='final';");
        app.Read(start,now.AddSeconds(1));
        app.SetQuiet(false);
        app.Read(start,now.AddSeconds(5));
        Assert(done==1,"ending quiet mode does not replay a settling completion");
        Sql("thread_history_1","UPDATE thread_turns SET turn_id='w',status='inProgress',completed_at=null,final_agent_item_id=null; UPDATE thread_items SET turn_id='w';");
        app.Read(start,now.AddSeconds(6));
        Sql("thread_history_1",$"UPDATE thread_turns SET status='completed',completed_at={s+7},final_agent_item_id='final';");
        app.Read(start,now.AddSeconds(8));
        app.Read(start,now.AddSeconds(11));
        Assert(done==2,"later completions resume after quiet mode");
        Sql("thread_history_1",$"DELETE FROM thread_items; UPDATE thread_turns SET turn_id='text',status='inProgress',started_at={s+12},completed_at=null,final_agent_item_id=null;");
        Assert(app.Read(start,now.AddSeconds(12)).Working,"text-only turn starts");
        Sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{id}}','text','answer','agentMessage','{"phase":"final_answer"}',10);
            UPDATE thread_turns SET status='completed',completed_at={{s+13}},final_agent_item_id='answer';
            """);
        app.Read(start,now.AddSeconds(14));
        Assert(done==2,"text-only answer waits for continuations");
        app.Read(start,now.AddSeconds(16)); app.Read(start,now.AddSeconds(19));
        Assert(done==3,"text-only answer emits exactly one task completion");
        foreach (var invalidAnswer in new[]{ "error", "commentary", "unanswered", "queued" })
        {
            Sql("thread_history_1",$"UPDATE thread_turns SET turn_id='{invalidAnswer}',status='inProgress',error_json=null,completed_at=null,final_agent_item_id=null; DELETE FROM thread_items;");
            app.Read(start,now.AddSeconds(20));
            var payload=invalidAnswer switch {
                "commentary" => "{\"phase\":\"commentary\"}",
                "unanswered" => "{\"phase\":\"final_answer\",\"questions\":[{}]}",
                _ => "{\"phase\":\"final_answer\"}"
            };
            if(invalidAnswer=="queued") Sql("queue_1",$"INSERT INTO queued_items(thread_id) VALUES ('{id}');");
            Sql("thread_history_1",$$"""
                INSERT INTO thread_items VALUES ('{{id}}','{{invalidAnswer}}','last','agentMessage','{{payload}}',11);
                UPDATE thread_turns SET status='completed',completed_at={{s+21}},final_agent_item_id='last',
                    error_json={{(invalidAnswer=="error" ? "'{}'" : "null")}};
                """);
            app.Read(start,now.AddSeconds(21)); app.Read(start,now.AddSeconds(24));
            Sql("queue_1","DELETE FROM queued_items");
            app.Read(start,now.AddSeconds(25)); app.Read(start,now.AddSeconds(28));
            Assert(done==3,"no completion after "+invalidAnswer);
        }
        Sql(".codex-global-state","UPDATE settings SET value='\"other\"' WHERE scope='global';");
        var other = app.Read(start,now);
        Assert(!other.Quota.Contains("%") && other.WeekQuota==null && !other.Titles.Contains("任务甲"),"identity change drops both periods");
        Sql(".codex-global-state","UPDATE settings SET value='\"missing\"' WHERE scope='global';");
        var invalid = app.Read(start,now);
        Assert(!invalid.Connected && invalid.Running && invalid.Titles.Length==0,"missing identity");
        var tracker = new CodexTracker();
        var row = snap.Rows[0];
        var ended = row with { State="completed",Answered=true,Ended=s };
        CodexTracker.Result Observe(CodexTaskRow r,int t=0)=>tracker.Observe([r],start,now.AddSeconds(t));
        var request=row with {Waiting=true};
        Assert(Observe(request).Status==CodexState.InputStatus,"flag explicit question");
        Assert(Observe(row with{Turn="new"}).Status=="正在执行","new turn clears unanswered prompt");
        tracker.Clear();Observe(request);Observe(ended,1);
        Assert(Observe(ended,4).Events.Single().Name==row.Name&&Observe(ended,8).Events.Count==0,"direct question to final answer without an intermediate poll");
        tracker.Clear();Observe(request);Observe(ended with {State="interrupted"},1);
        Assert(Observe(ended,4).Events.Count==0,"interruption forgets outstanding prompt");
        tracker.Clear();Observe(request);Observe(ended with {Turn="other"},1);
        Assert(Observe(ended with {Turn="other"},4).Events.Count==0,"pending input never transfers to a different turn");
        foreach (string flag in new[]{"waitingOnApproval","waitingOnUserInput"})
            Assert(Observe(row with {State=flag}).Status==CodexState.InputStatus, "explicit waiting status");
        foreach (var passive in new[]{row, row with{GoalState="paused"},row with{GoalState="blocked"},
                     row with{GoalState="budgetLimited"},ended with{Queued=true},ended with{GoalState="active",GoalId="g"},
                     request with{Turn=""},request with{State="interrupted"},request with{State="failed"},
                     request with{UpdatedMs=ms-16*60000},request with{UpdatedMs=ms+60000},
                     request with{GoalId="g",GoalUpdatedMs=ms,GoalState="complete"}})
            Assert(Observe(passive).Status!=CodexState.InputStatus,"no prompt for passive, stale or ended state");
        var multiple=tracker.Observe([row,request with{Thread="alt",Name="待确认"}],start,now);
        Assert(multiple.Activities.Select(a=>a.Status).SequenceEqual(new[]{"等待你操作","正在执行"}),"each prompt paired with its own activity");
        var sameTitle=tracker.Observe([row with{Started=s-180},request with{Thread="alt",Started=s-75}],start,now);
        Assert(sameTitle.Activities.Select(a=>a.Started?.ToUnixTimeSeconds()).SequenceEqual(new long?[]{s-75,s-180}),"duplicate titles retain distinct start times");
        Assert(Observe(row with{Started=s+7000}).Activities.Single().Started==null,"never invent start time in the future");
        Assert(multiple.Status==CodexState.InputStatus && multiple.Titles.SequenceEqual(new[]{"待确认",row.Name}),
            "actionable prompt before concurrent running task");
        tracker.Clear();
        Assert(Observe(ended).Events.Count==0 && Observe(ended,3).Events.Count==0,"no startup replay");
        foreach (var skip in new[] {
          ended with { State="interrupted" }, ended with { State="failed" }, ended with { State="canceled" },
          ended with { Waiting=true }, ended with { Queued=true }, ended with { Answered=false },
          ended with { Turn="other" }, ended with { State="cancelled" }, ended with { GoalId="g",GoalState="paused" },
          ended with { GoalState="blocked" }, ended with { GoalState="budgetLimited" }, ended with { GoalState="budget_limited" } })
        {
            tracker.Clear(); Observe(row); Observe(skip,1);
            Assert(Observe(skip,4).Events.Count==0,"no unsupported completion");
        }
        var goal = row with { GoalId="g",GoalState="active",GoalUpdatedMs=ms };
        var completed = ended with { GoalId="g", GoalState="complete", GoalUpdatedMs=ms };
        tracker.Clear(); Observe(goal); Observe(goal with { GoalState="complete" },1); Observe(completed,2);
        Assert(Observe(completed,5).Events.Single().Name==row.Name && Observe(completed,9).Events.Count==0,"goal transition once");
        Observe(goal,10); Observe(completed,11);
        Assert(Observe(completed,15).Events.Count==0,"old snapshots do not replay the same completion");
        Assert(Observe(completed with {Queued=true},16).Status=="排队中","queued request after a delivered completion");
        tracker.Clear(); Observe(goal);
        var answeredGoal=ended with { GoalId="g", GoalState="active" };
        Assert(Observe(answeredGoal,1).Events.Count==0 && Observe(answeredGoal,2).Events.Count==0,"wait for a continuation");
        Assert(Observe(answeredGoal,3).Events.Single().Name==row.Name && Observe(completed,6).Events.Count==0,
            "a terminal answer does not depend on a separate goal update or replay on one");
        tracker.Clear(); Observe(row); Observe(ended,1); Observe(ended with {Queued=true},2);
        Assert(Observe(ended,4).Events.Count==0 && Observe(ended,7).Events.Count==0,"queue cancels a settling completion permanently");
        tracker.Clear(); Observe(row); Observe(ended,1); Observe(row,2); Observe(ended,3);
        Assert(Observe(ended,4).Events.Count==0 && Observe(ended,5).Events.Count==1,"resumed work restarts the grace period");
        var quick=ended with { Turn="short",Started=s+1, Ended=s+2, UpdatedMs=(s+2)*1000 };
        tracker.Clear(); Observe(ended);
        Assert(Observe(quick,2).Events.Count==0 && Observe(quick,3).Events.Count==0 &&
            Observe(quick,4).Events.Single().Name==row.Name && Observe(quick,7).Events.Count==0,
            "a new short turn between two live polls delivers once after the grace period");
        tracker.Clear(); tracker.Observe([],start,now); Observe(quick,2);
        Assert(Observe(quick,4).Events.Count==1,"new thread after a clean baseline");
        tracker.Clear(); Observe(ended); tracker.Clear(); Observe(quick,2);
        Assert(Observe(quick,4).Events.Count==0,"no short-turn replay after reconnect");
        tracker.Clear(); Observe(ended); Observe(quick,18);
        Assert(Observe(quick,21).Events.Count==0,"no backfill after a long polling gap");
        tracker.Clear(); Observe(ended); Observe(quick with {Queued=true},2); Observe(quick,3);
        Assert(Observe(quick,6).Events.Count==0,"no short-turn replay after queue drains");
        tracker.Clear(); Observe(ended); Observe(quick,2); Observe(row with { Turn="next" },3);
        Assert(Observe(quick,5).Events.Count==0,"new work cancels a short turn during grace");
        tracker.Clear(); tracker.Observe([row,row with {Thread="b"}],start,now);
        var concurrent=new[]{ended with { Queued=true },ended with {Thread="b",Name="独立任务"}};
        tracker.Observe(concurrent,start,now.AddSeconds(1));
        Assert(tracker.Observe(concurrent,start,now.AddSeconds(4)).Events.Single().Name=="独立任务","queues are per conversation");
        tracker.Clear(); Observe(row); Observe(ended,1); Observe(row with {Turn="other"},2);
        Assert(Observe(ended,5).Events.Count==0,"a continuation cancels a settling reply");
        tracker.Clear(); Observe(row); Observe(ended with {Ended=s+40},1);
        Assert(Observe(ended with {Ended=s+40},5).Events.Count==0,"ignore future completion times");
        tracker.Clear(); Observe(goal); tracker.Clear();
        Assert(Observe(completed,4).Events.Count==0,"lost metadata");
        Assert(Observe(ended with {State="interrupted",Waiting=true}).Titles.Length==0,"cancelled request no longer waits for user input");
        Assert(Observe(row with { UpdatedMs=ms-20*60000 }).Status=="状态待确认","old inProgress stale");
        Assert(Observe(row with { UpdatedMs=ms-7200000 }).Titles.Length==0,"old process");
        QuotaSync.Check(tmp,id,file,now,Sql,Assert);
        Console.WriteLine($"{checkedCount} synthetic checks passed");
    }
}
