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
            for(int n=0;n<counts[0];n++)records+=Item("commandExecution");
            for(int n=0;n<counts[1];n++)records+=Item("fileChange");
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
            Yes(peers.All(p=>!Lamp(p).EndsWith("已回复")),style+" grace before the final reply");
            await Poll(6);
            Yes(peers.All(p=>Lamp(p).EndsWith("已回复")),style+" ordinary completed work uses the reply label");
            var lit=new bool[peers.Length];
            var highs=new int[peers.Length];
            var shots=new List<(int Ms,BitmapSource Image)>();
            var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<1820){
                for(int i=0;i<peers.Length;i++){
                    var on=BlueEdge(peers[i],out var bitmap);
                    if(i==0){
                        if(on&&!lit[i]&&highs[i]==0)Image(peers[i],(System.Windows.Controls.Grid)Get(peers[i],"shell"),"reply-"+style,false);
                        var pic=new CroppedBitmap(bitmap,new Int32Rect(13,0,444,83));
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
            }
            var dir=Directory.CreateDirectory(Path.Combine(root,"reply-"+style)).FullName;
            var delays=new List<int>();
            for(int k=0;k<shots.Count;k++){
                var png=new PngBitmapEncoder();png.Frames.Add(BitmapFrame.Create(shots[k].Image));
                using var dest=File.Create(Path.Combine(dir,$"frame-{k:0000}.png"));png.Save(dest);
                delays.Add(k==shots.Count-1?2100:Math.Max(1,shots[k+1].Ms-shots[k].Ms));
            }
            File.WriteAllLines(Path.Combine(dir,"delays.txt"),delays.Select(k=>k.ToString()));
            await Poll(9);
            Yes(peers.All(p=>((UIElement)Get(p,"glint")).Visibility!=Visibility.Visible),style+" repeated read stays dark");
            Call(Get(win,"logic"),"Clear");
        }
    }
}
