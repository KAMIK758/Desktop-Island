using System.Text.Json;
using Island;

// All databases, user identifiers and quota events in this test are synthetic.
internal static class QuotaSync
{
    internal static void Check(string home, string mainId, string mainFile, DateTimeOffset now,
        Action<string,string> sql, Action<bool,string> assert)
    {
        var s=now.ToUnixTimeSeconds();
        var ms=now.ToUnixTimeMilliseconds();
        var boot=now.AddHours(-2);
        const string spawn="""{"subagent":{"thread_spawn":{"depth":1}}}""";
        const string other="""{"subagent":{"other":"example"}}""";
        string Event(int used, int offset, int? shortUsed=null, string limit="codex") =>
            JsonSerializer.Serialize(new { timestamp=now.AddSeconds(offset).UtcDateTime.ToString("O"),
                type="event_msg", payload=new { type="token_count",rate_limits=new {limit_id=limit,
                primary=shortUsed==null?null:new {used_percent=shortUsed,window_minutes=300,resets_at=s+1800},
                secondary=new {used_percent=used,window_minutes=10080,resets_at=s+7200} } } })+"\n";

        (string Id,string File) Add(string source, string data, int offset, string role="subagent",
            string account="A", string user="B", int archived=0, bool outside=false)
        {
            var id=Guid.NewGuid().ToString("D");
            var file=Path.Combine(outside?home:Path.GetDirectoryName(mainFile)!,"rollout-test-"+id+".jsonl");
            FixtureClock.WriteAllText(file,data);
            sql("state_5",$"""
                INSERT INTO threads VALUES ('{id}','后台示例','{file.Replace("'","''")}',{ms+offset*1000},
                  '{account}','{user}',{archived},'{source}','{role}','Codex Desktop',null);
                """);
            return (id,file);
        }

        sql(".codex-global-state","UPDATE settings SET value='\"current\"' WHERE scope='global';");
        sql("state_5",$"DELETE FROM threads WHERE id!='{mainId}';");
        sql("thread_history_1",$"""
            DELETE FROM thread_items; DELETE FROM thread_turns;
            INSERT INTO thread_turns VALUES ('{mainId}','root',1,'inProgress',{s-10},null,null,null);
            """);
        FixtureClock.WriteAllText(mainFile,Event(2,-2100));
        using var app=new CodexSource(home);
        var done=0;
        app.Completed+=_=>done++;
        CodexState Read(int t)=>app.Read(boot,now.AddSeconds(t));
        assert(Read(0).Quota=="上次 · 本周剩余 98%","start with an old weekly sample from the main thread");
        var child=Add(spawn,Event(4,1),1);
        sql("thread_history_1",$"INSERT INTO thread_turns VALUES ('{child.Id}','sub',1,'inProgress',{s+1},null,null,null);");
        var synced=Read(2);
        assert(synced.Quota=="本周剩余 96%","issue 1: the newer child quota must replace the main thread's 98%");
        assert(synced.Titles.SequenceEqual(new[]{"任务甲"}) && synced.Working,"child is never a visible task");
        var bg=Add(other,Event(6,3),3,role:"internal");
        assert(Read(4).Quota=="本周剩余 94%","other background marker can update quota without the subagent role");
        sql("thread_history_1",$$"""
            INSERT INTO thread_items VALUES ('{{child.Id}}','sub','final','agentMessage','{"phase":"final_answer"}',1);
            UPDATE thread_turns SET status='completed',completed_at={{s+4}},final_agent_item_id='final' WHERE thread_id='{{child.Id}}';
            INSERT INTO thread_turns VALUES ('{{bg.Id}}','prompt',1,'waitingOnUserInput',{{s+3}},null,null,null);
            """);
        Read(5);
        var stable=Read(8);
        assert(stable.Working && !stable.NeedsInput && stable.Titles.Length==1 && done==0,
            "background questions and completions never become prompts or completion lights");

        Add(spawn,Event(71,9),9,account:"C");
        Add(other,Event(72,10),10,user:"D");
        Add(other,Event(73,11),11,archived:1);
        Add(spawn,Event(74,12),12,outside:true);
        Add("{invalid",Event(75,13),13);
        Add("""{"different":{"other":"example"}}""",Event(76,14),14);
        Add(other,Event(77,15,limit:"another-limit"),15);
        Add(spawn,Event(78,9000),16);
        assert(Read(17) is {Connected:true,Quota:"本周剩余 94%"} && done==0,
            "reject foreign owners, archived, malformed, unrelated, future and out-of-root records");
        Add(other,Event(82,16).Replace($"\"resets_at\":{s+7200}",$"\"resets_at\":{s-1}"),16);
        assert(Read(17).Quota=="本周剩余 94%","an already expired background event must not hide a live weekly window");
        FixtureClock.AppendAllText(bg.File,Event(8,18,21));
        assert(Read(19) is {Quota:"5 小时剩余 79%", WeekQuota:"本周剩余 92%"},
            "a background write updates both periods even when database timestamps do not change");
        FixtureClock.AppendAllText(bg.File,Event(5,14));
        assert(Read(19).WeekQuota=="本周剩余 92%","late append of an older sample must not roll the active window back");
        using (var restart=new CodexSource(home))
            assert(restart.Read(boot,now.AddSeconds(19)).WeekQuota=="本周剩余 92%","choose event time on cold start, not just append order");
        FixtureClock.AppendAllText(mainFile,Event(9,20,25));
        assert(Read(21) is {Quota:"5 小时剩余 75%", WeekQuota:"本周剩余 91%"},"main thread can take priority again");
        FixtureClock.AppendAllText(bg.File,Event(7,16,18));
        assert(Read(22).WeekQuota=="本周剩余 91%","file modification time cannot override a newer usage event");

        Add("vscode",Event(57,23),23,"user","C","D");
        assert(Read(24).WeekQuota=="本周剩余 91%","another desktop account never overwrites this one");
        sql(".codex-global-state","UPDATE settings SET value='\"other\"' WHERE scope='global';");
        assert(Read(25) is {Quota:"本周剩余 43%",WeekQuota:null},"account switch discards the old five-hour window");
        sql(".codex-global-state","UPDATE settings SET value='\"current\"' WHERE scope='global';");
        assert(Read(26).WeekQuota=="本周剩余 91%","switch back to the original account");
        for(int i=0;i<14;i++)
        {
            Add(other,Event(3,-60),27+i);
            Add("vscode",Event(3,-60),27+i,"user");
        }
        assert(Read(42).WeekQuota=="本周剩余 91%","busy background or main metadata does not evict the latest main event");
        FixtureClock.AppendAllText(child.File,Event(12,43,30));
        var busy=Read(44);
        assert(busy is {Quota:"5 小时剩余 70%",WeekQuota:"本周剩余 88%"} && done==0,
            "a child outside the first five metadata rows can still update both periods");
        assert(Read(1800) is {Quota:"本周剩余 88%",WeekQuota:null},"an expired short window yields to the week");
        assert(Read(7200).Quota=="额度待更新","a reset never revives an expired balance");

        // Once the renderer is reused its local account mapping can still change.
        // No other in-memory result should survive this change in ownership.
        var previousOwner=CodexMetadata.Read(home,now).Owner;
        sql(".codex-global-state","""
            UPDATE settings SET value='{"[\"C\",\"D\",\"local\"]":{}}' WHERE scope='electron-owner-atoms:current';
            """);
        var replacement=CodexMetadata.Read(home,now);
        assert(replacement.Owner!=previousOwner && replacement.Rows.All(r=>r.Name!="任务甲"),
            "account remap is a new scope even with an unchanged renderer");
        assert(Read(27).Quota=="本周剩余 43%","same-renderer remap selects only the new profile");

        var row=new CodexQuotaFile(mainId,mainFile,ms);
        var reader=new CodexQuota();
        (string Quota,string Detail,string? WeekQuota) Balance(int t=0)=>
            reader.Read(home,[row],now.AddSeconds(t));
        string Gap(int size)=>new string('x',size)+"\n";
        FixtureClock.WriteAllText(mainFile,Event(4,-2,9)+Gap(1100000)+Event(2,-50));
        assert(Balance() is {Quota:"5 小时剩余 91%",WeekQuota:"本周剩余 96%"},
            "cold read compares event times across large gaps");
        FixtureClock.AppendAllText(mainFile,Event(6,-1,11)+Gap(80000)+Event(5,-20));
        assert(Balance().WeekQuota=="本周剩余 94%","same poll can contain a large reply and a stale trailing sample");
        FixtureClock.AppendAllText(mainFile,Event(7,17,12)+Event(8,32,13));
        assert(Balance().WeekQuota=="本周剩余 94%","no early publication of future samples");
        FixtureClock.AppendAllText(mainFile,Gap(72000));
        assert(Balance(1).WeekQuota=="本周剩余 94%","appending data keeps the pending clock check");
        assert(Balance(2).WeekQuota=="本周剩余 93%" && Balance(17).WeekQuota=="本周剩余 92%",
            "each future sample is reconsidered at its eligibility time without a file write");
        FixtureClock.AppendAllText(mainFile,Event(9,33,14).TrimEnd());
        assert(Balance(34).WeekQuota=="本周剩余 92%","partial event does not replace the cache");
        FixtureClock.AppendAllText(mainFile,"\n");
        assert(Balance(35).WeekQuota=="本周剩余 91%","newline completes a split record");
        FixtureClock.WriteAllText(mainFile,Event(2,30));
        assert(Balance(36).Quota=="本周剩余 98%","truncation invalidates the append cache");
    }
}
