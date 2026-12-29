using System;
using System.Diagnostics;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

static partial class Integration
{
    [DllImport("winsqlite3.dll")]static extern int sqlite3_open([MarshalAs(UnmanagedType.LPUTF8Str)] string file,out nint db);
    [DllImport("winsqlite3.dll")]static extern int sqlite3_exec(nint db,[MarshalAs(UnmanagedType.LPUTF8Str)] string statement,nint callback,nint arg,nint error);
    [DllImport("winsqlite3.dll")]static extern int sqlite3_close(nint db);

    // Measure actual rendered sky-blue pixels across a horizontal edge.
    // The brush is sourced from the test window's visual tree only.
    static bool BlueEdge(Window win,out RenderTargetBitmap bitmap){
        var drawing=new DrawingVisual();
        using(var dc=drawing.RenderOpen()){
            var bounds=new Rect(0,0,win.ActualWidth,120);
            dc.DrawRectangle(new VisualBrush((Visual)win.Content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=bounds},null,bounds);
        }
        int width=(int)Math.Round(win.ActualWidth);
        bitmap=new RenderTargetBitmap(width,120,96,96,PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var bytes=new byte[width*120*4];
        bitmap.CopyPixels(bytes,width*4,0);
        for(int j=0;j<120;j++){
            int n=0;
            for(int i=0;i<width;i++){
                int pos=(j*width+i)*4;
                if(bytes[pos]>145&&bytes[pos+1]>104&&bytes[pos]-bytes[pos+2]>75)n++;
            }
            if(n>120)return true;
        }
        return false;
    }

    static async Task SignalProbe(Window win,Assembly assembly){
        await Task.Delay(500);
        var peers=((System.Collections.IEnumerable)Get(win,"members")).Cast<Window>().ToArray();
        var home=Directory.CreateDirectory(Path.Combine(root,"fixture-"+Guid.NewGuid().ToString("N"))).FullName;
        var countsFile=Path.Combine(root,"signal-counts.txt");
        var counts=File.Exists(countsFile)?File.ReadAllText(countsFile).Trim().Split(' ').Select(int.Parse).ToArray():new[]{3,1,2,3};
        if(counts.Length!=4||counts.Any(n=>n<1||n>500)||counts[3]!=counts[2]+1)throw new Exception("Bad signal counts");
        Log($"Inputs: commands={counts[0]} edits={counts[1]} questions={counts[2]} userMarkers={counts[3]}");
        void Sql(string file,string sql){
            if(sqlite3_open(Path.Combine(home,file+".sqlite"),out var db)!=0)throw new IOException(file);
            try{if(sqlite3_exec(db,sql,0,0,0)!=0)throw new IOException("Fixture: "+file);}
            finally{sqlite3_close(db);}
        }
        long stamp=DateTimeOffset.UtcNow.ToUnixTimeSeconds();
        string id=Guid.NewGuid().ToString("D");
        Sql("state_5",$"""
            CREATE TABLE threads(id,name,rollout_path,updated_at_ms,creator_account_id,creator_user_id,archived,source,thread_source,originator,attached_thread_parent_id);
            INSERT INTO threads VALUES ('{id}','本地演示','','{stamp*1000}','a','b',0,'vscode','user','Codex Desktop',null);
            """);
        Sql(".codex-global-state","""
            CREATE TABLE settings(scope,key,value);
            INSERT INTO settings VALUES ('global','electron-renderer-content-owner','"local"'),
              ('electron-owner-atoms:local','settings-workspace-owner-v1','{"[\"a\",\"b\",\"local\"]":{}}');
            """);
        Sql("queue_1","CREATE TABLE queued_items(thread_id)");
        Sql("goals_1","CREATE TABLE thread_goals(thread_id,goal_id,status,updated_at_ms)");
        void History(string sql)=>Sql("thread_history_1",sql);
        History("""
            CREATE TABLE thread_turns(thread_id,turn_id,rollout_ordinal,status,started_at,completed_at,error_json,final_agent_item_id);
            CREATE TABLE thread_items(thread_id,turn_id,item_id,item_type,item_json,rollout_ordinal);
            """);
        var sourceType=assembly.GetType("Island.CodexSource")!;
        using var source=(IDisposable)Activator.CreateInstance(sourceType,BindingFlags.Instance|BindingFlags.NonPublic,null,new object[]{home},null)!;
        Call(win,"ConnectCodex",source);
        win.GetType().GetField("runAlertClock",Access)!.SetValue(win,true);
        var prefs=Get(win,"prefs");
        string Lamp(Window w)=>AutomationProperties.GetName((FrameworkElement)Get(w,"glint"));
        async Task Poll(int offset){
            var state=Call(source,"Read",DateTimeOffset.FromUnixTimeSeconds(stamp-3600),DateTimeOffset.FromUnixTimeSeconds(stamp+offset))!;
            Call(source,"Publish",state);
            await win.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
            foreach(var w in peers)w.UpdateLayout();
        }
        // Exercise the production reader, state publication and WPF layout after
        // a desktop restart. All files and rendered labels here are synthetic.
        var sessions=Directory.CreateDirectory(Path.Combine(home,"sessions")).FullName;
        var trace=Path.Combine(sessions,$"rollout-local-{id}.jsonl");
        string Sample(long at,long fiveReset,int weekUsed,int fiveUsed=14)=>System.Text.Json.JsonSerializer.Serialize(new {
            timestamp=DateTimeOffset.FromUnixTimeSeconds(at).UtcDateTime.ToString("O"),
            type="event_msg",payload=new {type="token_count",rate_limits=new {limit_id="codex",
                primary=new {used_percent=fiveUsed,window_minutes=300,resets_at=fiveReset},
                secondary=new {used_percent=weekUsed,window_minutes=10080,resets_at=stamp+460800}
            }}
        })+"\n";
        static IEnumerable<string> Lines(DependencyObject root){
            if(root is System.Windows.Controls.TextBlock t)yield return t.Text;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(root);i++)
                foreach(var s in Lines(VisualTreeHelper.GetChild(root,i)))yield return s;
        }
        static string[] Contents(Window w)=>Lines((DependencyObject)Get(w,"page")).ToArray();
        async Task ShowSample(string name){
            foreach(var w in peers){Call(w,"Draw",false,false);w.UpdateLayout();}
            await Task.Delay(330);
            Image(win,(System.Windows.Controls.Grid)Get(win,"shell"),name);
        }
        var place=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0);
        prefs.GetType().GetProperty("Place")!.SetValue(prefs,place);
        prefs.GetType().GetProperty("Cached")!.SetValue(prefs,Activator.CreateInstance(assembly.GetType("Island.Reading")!,
            new object?[]{place,DateTimeOffset.Now,2,18,true}));
        prefs.GetType().GetProperty("Floating")!.SetValue(prefs,true);
        var prior=stamp-11*3600;
        History($"INSERT INTO thread_turns VALUES ('{id}','earlier',1,'completed',{prior-120},{prior},null,null);");
        File.WriteAllText(trace,Sample(prior,stamp-3600,28));
        Sql("state_5",$"UPDATE threads SET rollout_path='{trace.Replace("'","''")}',updated_at_ms={(prior*1000)}");
        await Poll(0);
        await ShowSample("quota-last");
        Yes(peers.All(w=>Contents(w).Contains("上次 · 本周剩余 72%")&&!Contents(w).Any(s=>s.Contains("5 小时"))),
            "Cold start 11h gap: marked weekly sample, expired five-hour window absent");
        var stopped=Call(source,"Read",null!,DateTimeOffset.FromUnixTimeSeconds(stamp))!;
        Call(source,"Publish",stopped);
        await win.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
        foreach(var w in peers)w.UpdateLayout();
        Yes(peers.All(w=>!Contents(w).Any(s=>s.Contains("剩余"))),"Desktop exit hides account percentages");
        await Poll(0);
        Yes(peers.All(w=>Contents(w).Contains("上次 · 本周剩余 72%")),"Restart restores labelled local sample");
        // Issue #1, using only local fixtures. Leave the previous main thread
        // idle while a child starts, finishes and reports a newer balance.
        string Weekly(long at,int percent)=>System.Text.Json.JsonSerializer.Serialize(new {
            timestamp=DateTimeOffset.FromUnixTimeSeconds(at).UtcDateTime.ToString("O"),
            type="event_msg",payload=new {type="token_count",rate_limits=new {limit_id="codex",
                secondary=new {used_percent=percent,window_minutes=10080,resets_at=stamp+460800}
            }}
        })+"\n";
        (string Id,string File) Worker(string source, string role, string sample, string owner="a"){
            var worker=Guid.NewGuid().ToString("D");
            var path=Path.Combine(sessions,$"rollout-worker-{worker}.jsonl");
            File.WriteAllText(path,sample);
            Sql("state_5",$"INSERT INTO threads VALUES ('{worker}','内部演示','{path.Replace("'","''")}',{stamp*1000},'{owner}','b',0,'{source}','{role}','Codex Desktop',null);");
            return (worker,path);
        }
        bool NoWorkerUi(Window w){
            var agent=Get(w,"agent");
            var titles=(string[])agent.GetType().GetProperty("Titles")!.GetValue(agent)!;
            return titles.Length==0 && !Lamp(w).Contains("等待你操作") && !Lamp(w).Contains("任务完成")
                && !Contents(w).Any(t=>t.Contains("内部演示"));
        }
        File.AppendAllText(trace,Weekly(stamp-2100,2));
        await Poll(0);
        await ShowSample("sync-before");
        Yes(peers.All(w=>Contents(w).Contains("上次 · 本周剩余 98%")),"Both displays start from last-known 98%");
        const string spawn="""{"subagent":{"thread_spawn":{"depth":1}}}""";
        const string other="""{"subagent":{"other":"fixture"}}""";
        var child=Worker(spawn,"subagent",Weekly(stamp-2,4));
        History($"INSERT INTO thread_turns VALUES ('{child.Id}','child',1,'inProgress',{stamp-9},null,null,null);");
        await Poll(0);
        await ShowSample("sync-child");
        Yes(peers.All(w=>Contents(w).Contains("本周剩余 96%") && NoWorkerUi(w)),
            "Child updates weekly 98% to 96% on both screens with no extra task");
        History($$"""
            INSERT INTO thread_items VALUES ('{{child.Id}}','child','answer','agentMessage','{"phase":"final_answer"}',1);
            UPDATE thread_turns SET status='completed',completed_at={{stamp}},final_agent_item_id='answer' WHERE thread_id='{{child.Id}}';
            """);
        await Poll(0);await Poll(3);
        Yes(peers.All(NoWorkerUi),"No blue completion card or extra title after a child finishes");
        File.AppendAllText(trace,Sample(stamp,stamp+14400,28));
        Sql("state_5",$"UPDATE threads SET updated_at_ms={stamp*1000}");
        await Poll(0);
        await ShowSample("quota-compact");
        Yes(peers.All(w=>Contents(w).Contains("5 小时剩余 86%")&&!Contents(w).Any(s=>s.Contains("本周"))),
            "Fresh event: only the five-hour amount in compact on all displays");
        foreach(var w in peers)w.GetType().GetField("peek",Access)!.SetValue(w,true);
        await ShowSample("quota-peek");
        Yes(peers.All(w=>Contents(w).Contains("5 小时剩余 86%")&&Contents(w).Contains("本周剩余 72%")&&Contents(w).Contains("18°C")),
            "Hover shows five hours, week and weather together");
        foreach(var w in peers)Call(w,"Collapse");
        Call(win,"Open",Enum.Parse(assembly.GetType("Island.View")!,"Home"));
        await ShowSample("quota-open");
        Yes(Contents(win).Contains("5 小时剩余 86%")&&!Contents(win).Any(s=>s.Contains("重置")||s.Contains("记录")||s.Contains("本周")),
            "Panel leaves only the main quota visible");
        var tips=Lines((DependencyObject)Call(win,"QuotaTip")!).ToList();
        string Reset(long time)=>DateTimeOffset.FromUnixTimeSeconds(time).LocalDateTime.ToString("MM/dd HH:mm")+" 重置";
        Yes(tips.Contains("5 小时剩余 86%")&&tips.Contains("本周剩余 72%")&&
            tips.Contains(Reset(stamp+14400))&&tips.Contains(Reset(stamp+460800)),
            "Quota hover shows both exact reset times from the current sample");
        Call(win,"Collapse");
        foreach(var w in peers){w.GetType().GetField("peek",Access)!.SetValue(w,true);Call(w,"Draw",false,false);}
        File.AppendAllText(trace,Sample(stamp,stamp+14400,29));
        await Poll(0);
        Yes(peers.All(w=>Contents(w).Contains("本周剩余 71%")),"Week-only change refreshes an open preview");
        var bg=Worker(other,"internal",Sample(stamp+1,stamp+14400,31,17));
        History($"INSERT INTO thread_turns VALUES ('{bg.Id}','other',1,'waitingOnUserInput',{stamp},null,null,null);");
        await Poll(1);
        await ShowSample("sync-preview");
        Yes(peers.All(w=>Contents(w).Contains("5 小时剩余 83%") && Contents(w).Contains("本周剩余 69%")
            && NoWorkerUi(w)),"Open previews receive both balances without a background question");
        Worker(spawn,"subagent",Sample(stamp+2,stamp+14400,90,98),"different");
        await Poll(2);
        Yes(peers.All(w=>Contents(w).Contains("5 小时剩余 83%") && Contents(w).Contains("本周剩余 69%")
            && NoWorkerUi(w)),"Foreign account ignored on both displays");
        File.AppendAllText(trace,Sample(stamp+3,stamp+14400,32,19));
        await Poll(3);
        Yes(peers.All(w=>Contents(w).Contains("5 小时剩余 81%") && Contents(w).Contains("本周剩余 68%")
            && NoWorkerUi(w)),"Main thread subsequently updates both open previews");
        foreach(var w in peers)Call(w,"Collapse");
        await Task.Delay(390);
        await (Task)Call(win,"LoadApps")!;
        var logic=Get(win,"logic");
        object App(string name)=>Enum.Parse(assembly.GetType("Island.ChatApp")!,name);
        bool FirstOnBoth(string title,string older)=>peers.All(w=>{
            var text=Lines((DependencyObject)Get(w,"notices")).ToList();
            return text.IndexOf(title)>=0&&text.IndexOf(title)<text.IndexOf(older);
        });
        void Chat(string title,string body)=>Call(win,"Notify",title,body,0);
        void ClearNotices(){
            Call(logic,"Clear");
            foreach(var w in peers){Call(w,"Draw",false,false);w.UpdateLayout();}
            Call(win,"Schedule");
        }
        // These are local UI events only. Acknowledge acts on the test model;
        // it never activates the actual messaging applications.
        Chat("微信 · 小林","图纸收到了。");
        await Task.Delay(340);
        Call(win,"Notify","Codex 任务完成","装配图检查",4);
        var deadline=(long)logic.GetType().GetProperty("CompletionUntil")!.GetValue(logic)!;
        await ShowSample("priority-reply");
        Yes(FirstOnBoth("Codex 任务完成","小林")&&peers.All(w=>Lamp(w).EndsWith("Codex 任务完成")&&BlueEdge(w,out _)),
            "New blue rendered above open WeChat cards");
        Chat("QQ · 设计小组","明天一起核对。");
        await ShowSample("priority-chat");
        Yes(FirstOnBoth("设计小组","Codex 任务完成")&&peers.All(w=>Lamp(w).EndsWith("消息提醒")),
            "Later QQ takes over first line and green rim");
        // Reveal blue in the middle of its second crest. A restarted animation
        // would still be completely dark 80 ms after this acknowledgement.
        await Task.Delay((int)Math.Max(0,deadline-1250-Environment.TickCount64));
        Call(win,"Acknowledge",App("QQ"));
        foreach(var w in peers){Call(w,"Draw",false,false);w.UpdateLayout();}
        await Task.Delay(85);
        Yes(FirstOnBoth("Codex 任务完成","小林")&&peers.All(w=>BlueEdge(w,out _)),
            "Interrupted completion resumes inside its original second pulse");
        Call(win,"Notify","倒计时结束","",3);
        await ShowSample("priority-timer");
        Yes(FirstOnBoth("倒计时结束","Codex 任务完成")&&peers.All(w=>Lamp(w).EndsWith("倒计时结束")),
            "Timer overrides completion and WeChat");
        ClearNotices();
        foreach(var floating in new[]{true,false}){
            var style=floating?"capsule":"waterfall";
            string turn=floating?"one":"two";
            prefs.GetType().GetProperty("Floating")!.SetValue(prefs,floating);
            foreach(var w in peers){
                var desktop=w.GetType().GetField("desktop",Access)!;
                desktop.SetValue(w,Enum.Parse(desktop.FieldType,"Normal"));
            }
            int ordinal=0;
            string Item(string kind,string json="{}")=>$"INSERT INTO thread_items VALUES ('{id}','{turn}','m{++ordinal}','{kind}','{json}',{ordinal});";
            string records=Item("userMessage");
            if(floating)for(int n=0;n<counts[0];n++)records+=Item("commandExecution");
            if(floating)for(int n=0;n<counts[1];n++)records+=Item("fileChange");
            History($"DELETE FROM thread_turns; DELETE FROM thread_items; INSERT INTO thread_turns VALUES ('{id}','{turn}',1,'inProgress',{stamp-10},null,null,null);"+records);
            await Poll(0);
            Yes(peers.All(p=>Lamp(p).EndsWith("工作中")),style+" metadata -> running");
            for(int n=0;n<counts[2];n++){
                History(Item("agentMessage","{\"phase\":\"final_answer\",\"questions\":[{}]}"));
                await Poll(1);
                Yes(peers.All(p=>Lamp(p).Contains("等待你操作")),style+" unanswered question -> orange");
                History(Item("userMessage"));
                if(floating||n<counts[2]-1){
                    await Poll(2);
                    Yes(peers.All(p=>Lamp(p).EndsWith("工作中")),style+" answer -> running");
                }
            }
            History(Item("agentMessage","{\"phase\":\"final_answer\",\"questions\":null}")+
                $"UPDATE thread_turns SET status='completed',completed_at={stamp+3},final_agent_item_id='m{ordinal}';");
            await Poll(3);
            Yes(peers.All(p=>!Lamp(p).EndsWith("Codex 任务完成")),style+" grace before the final reply");
            string olderApp=floating?"WeChat":"QQ";
            Chat(floating?"微信 · 小林":"QQ · 设计小组","测试提醒");
            Call(logic,"Expire",Environment.TickCount64+5100);
            foreach(var w in peers){Call(w,"Draw",false,false);w.UpdateLayout();}
            Yes(peers.All(w=>Lamp(w).EndsWith("消息提醒")),style+" earlier pending "+olderApp);
            await Poll(6);
            Yes(peers.All(p=>Lamp(p).EndsWith("Codex 任务完成")&&Lines((DependencyObject)Get(p,"notices")).Contains("Codex 任务完成")),
                style+(floating?" tool":" text-only")+" turn shows the same completion card and accessible light");
            var lit=new bool[peers.Length];
            var highs=new int[peers.Length];
            var edges=peers.Select(_=>new List<long>()).ToArray();
            var shots=new List<(int Ms,BitmapSource Image)>();
            var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<3780){
                for(int i=0;i<peers.Length;i++){
                    var on=BlueEdge(peers[i],out var bitmap);
                    if(lit[i]!=on)edges[i].Add(clock.ElapsedMilliseconds);
                    if(i==0){
                        if(on&&shots.Count>0&&shots[^1].Ms<600&&clock.ElapsedMilliseconds>=600)
                            Image(peers[i],(System.Windows.Controls.Grid)Get(peers[i],"shell"),"reply-"+style,false);
                        var pic=new CroppedBitmap(bitmap,new Int32Rect((bitmap.PixelWidth-444)/2,0,444,83));
                        pic.Freeze();shots.Add(((int)clock.ElapsedMilliseconds,pic));
                    }
                    if(!lit[i]&&on)highs[i]++;
                    lit[i]=on;
                }
                await Task.Delay(18);
            }
            for(int i=0;i<peers.Length;i++){
                int dpi=(int)Math.Round(VisualTreeHelper.GetDpi(peers[i]).PixelsPerInchX);
                Yes(highs[i]==2&&!lit[i],style+" dpi="+dpi+" rendered blue peaks="+highs[i]);
                var e=edges[i];
                Yes(e.Count==4&&e[1]-e[0]>=850&&e[3]-e[2]>=850&&e[2]-e[1]>=230&&e[3]>2830&&e[3]<3650,
                    style+" dpi="+dpi+" blue transitions ms="+string.Join(",",e));
            }
            var dir=Directory.CreateDirectory(Path.Combine(root,"reply-"+style)).FullName;
            var delays=new List<int>();
            for(int k=0;k<shots.Count;k++){
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(shots[k].Image));
                using var dest=File.Create(Path.Combine(dir,$"frame-{k:0000}.png"));png.Save(dest);
                delays.Add(k==shots.Count-1?2100:Math.Max(1,shots[k+1].Ms-shots[k].Ms));
            }
            File.WriteAllLines(Path.Combine(dir,"delays.txt"),delays.Select(k=>k.ToString()));
            await Task.Delay(360);
            Yes(peers.All(w=>Lamp(w).EndsWith("消息提醒")&&((UIElement)Get(w,"glint")).Visibility==Visibility.Visible),
                style+" earlier unread resumes when completion card expires");
            Call(win,"Acknowledge",App(olderApp));
            await Poll(11);
            Yes(peers.All(p=>((UIElement)Get(p,"glint")).Visibility!=Visibility.Visible),style+" repeated read stays dark");
            ClearNotices();
        }

        // Switch in place, including an already open history and two unrelated
        // active notices. A reused renderer must not keep another user's UI.
        var secondId=Guid.NewGuid().ToString("D");
        Sql("state_5",$"INSERT INTO threads VALUES ('{secondId}','乙的示例任务','',{stamp*1000},'c','d',0,'vscode','user','Codex Desktop',null);");
        void Remap(bool second)=>Sql(".codex-global-state",second
            ? """UPDATE settings SET value='{"[\"c\",\"d\",\"local\"]":{}}' WHERE scope='electron-owner-atoms:local';"""
            : """UPDATE settings SET value='{"[\"a\",\"b\",\"local\"]":{}}' WHERE scope='electron-owner-atoms:local';""");
        object? Property(object o,string name)=>o.GetType().GetProperty(name,Access)!.GetValue(o);
        int Recent(string kind)=>((System.Collections.IEnumerable)Property(logic,"Recent")!).Cast<object>()
            .Count(row=>Property(row,"Light")!.ToString()==kind);
        bool Stale(Window w)=>Lines((DependencyObject)Get(w,"notices")).Concat(Contents(w)).Any(s=>s.Contains("甲的演示"));
        Call(logic,"ClearHistory");
        Chat("微信 · 演示","这是本地提醒");
        Call(win,"Notify","倒计时结束","",3);
        Call(win,"Notify","Codex 等待你操作","",5);
        Call(win,"Notify","Codex 任务完成","甲的演示",4);
        Call(win,"Open",Enum.Parse(assembly.GetType("Island.View")!,"History"));
        win.UpdateLayout();
        Yes(Recent("Waiting")==1 && Recent("Completed")==1 && Stale(win),"Synthetic account A in history");
        Remap(true);
        await Poll(12);
        Yes(Recent("Waiting")==0 && Recent("Completed")==0 && peers.All(w=>!Stale(w))
            && (long)Property(logic,"CompletionUntil")! == 0,"An in-place profile change clears cards, history and light on all screens");
        Yes(Recent("Timer")==1 && Recent("Notification")==1 && Get(logic,"TimerDone")!=null,
            "Changing Codex profile preserves chat and timer notices");
        Call(win,"Collapse");
        ClearNotices();
        Call(win,"Notify","Codex 任务完成","甲的演示",4);
        var away=Call(source,"Read",null!,DateTimeOffset.FromUnixTimeSeconds(stamp+13))!;
        Call(source,"Publish",away);
        await win.Dispatcher.InvokeAsync(()=>{},DispatcherPriority.ContextIdle);
        Yes(peers.All(w=>!Stale(w)) && Recent("Completed")==0 && (long)Property(logic,"CompletionUntil")! == 0,
            "A disconnected desktop immediately clears active completion cards");
        Remap(false);
        await Poll(14);
        ClearNotices();

        // A completion may be queued on the desktop dispatcher while the
        // reader is already on B. Inspect the intervening frame as well as B.
        Call(logic,"ClearHistory");
        ((Action<string>)Get(source,"Completed"))("甲的演示");
        bool flashed=false;
        var pending=win.Dispatcher.InvokeAsync(()=>flashed=Recent("Completed")>0 || peers.Any(Stale));
        Remap(true);
        await Poll(15);
        await pending;
        Yes(!flashed && Recent("Completed")==0 && peers.All(w=>!Stale(w)),
            "A completion queued just before the switch never flashes on B");

        // A and B can have the same task label and waiting state. Treat B's
        // prompt as a new one, without keeping or duplicating A's prompt.
        Sql("state_5",$"UPDATE threads SET name='同名演示',updated_at_ms={stamp*1000} WHERE id IN ('{id}','{secondId}');");
        History($"DELETE FROM thread_turns; DELETE FROM thread_items;"+
            $"INSERT INTO thread_turns VALUES ('{id}','aa',1,'waitingOnUserInput',{stamp},null,null,null),"+
            $"('{secondId}','bb',1,'waitingOnUserInput',{stamp},null,null,null);");
        await Poll(16);
        long WaitingOrder()=>(long)Property(((System.Collections.IEnumerable)Property(logic,"Recent")!).Cast<object>()
            .Single(row=>Property(row,"Light")!.ToString()=="Waiting"),"Order")!;
        long oldOrder=WaitingOrder();
        Remap(false);
        await Poll(17);
        Yes(WaitingOrder()>oldOrder && peers.All(w=>Lamp(w).Contains("等待你操作")),
            "Same-label waiting state is republished once for the new user");
        ClearNotices();
    }
}
