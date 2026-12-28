using System.Diagnostics;
using System.Text.Json;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
namespace Island;
internal partial class Notch
{
    async Task CheckLights(CodexState sample,MediaInfo song,Action<string> log){
        void Check(bool ok,string name){if(!ok)throw new InvalidOperationException(name);log("OK "+name);}
        static IEnumerable<Button> Buttons(DependencyObject node){
            if(node is Button b)yield return b;
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++)
                foreach(var child in Buttons(VisualTreeHelper.GetChild(node,i)))yield return child;
        }
        void Redraw()=>Each(n=>{n.Draw(false);n.UpdateLayout();});
        await Task.Delay(500);
        var peers=members.ToArray();
        var other=peers.Last();
        bool All(Func<Notch,bool> check)=>peers.All(check);
        void Click(string name){
            var button=Buttons(other.page).First(b=>AutomationProperties.GetName(b)==name);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Redraw();
        }
        Each(n=>{n.desktop=Desktop.Normal;n.Music(song);});
        Redraw();
        Check(All(n=>!n.glint.IsVisible&&!n.glint.Moving),"No clocks or glow before a message");
        var old=JsonSerializer.Deserialize<Preferences>("""{"Floating":true}""")!;
        Check(old.Floating&&old.LightLevel==1,"Existing capsule choice uses brighter default");
        logic.Chat("微信 · 测试","新消息",Now);Redraw();
        Check(All(n=>n.glint.Kind==LightKind.Notification&&n.shape==Shape.Alerts),"Chat lights immediately during initial five seconds");
        logic.Expire(Now+5000);
        using var proc=Process.GetCurrentProcess();
        foreach(bool capsule in new[]{false,true}){
            prefs.Floating=capsule;Redraw();await Task.Delay(210);
            Check(All(n=>n.glint.IsVisible&&n.glint.ClosedTrack==capsule&&n.glint.Moving==Animate&&
                !n.glint.IsHitTestVisible&&n.glint.CoreWidth>2&&n.glint.PathLength>180),"Shape, width and hit testing on every screen, capsule="+capsule);
            if(Animate){
                var points=peers.ToDictionary(n=>n,n=>new List<Point>());
                TimeSpan cpu=proc.TotalProcessorTime;
                var watch=Stopwatch.StartNew();
                var duration=peers.Max(n=>n.glint.SweepSeconds)*(capsule?1:2)+.23;
                while(watch.Elapsed.TotalSeconds<duration){
                    foreach(var n in peers)points[n].Add(n.glint.SamplePoint);
                    await Task.Delay(25);
                }
                log($"capsule={capsule} monitors={peers.Length} seconds={watch.Elapsed.TotalSeconds:F2} cpu={(proc.TotalProcessorTime-cpu).TotalSeconds/watch.Elapsed.TotalSeconds*100/Environment.ProcessorCount:F3}% privateMiB={PrivateWorkingSet(proc)/1048576d:F2}");
                foreach(var n in peers){
                    var values=points[n];
                    double w=n.glint.ActualWidth,h=n.glint.ActualHeight;
                    var steps=values.Zip(values.Skip(1),(a,b)=>(a-b).Length).ToArray();
                    log($"DPI={GetDpiForWindow(n.handle)} samples={values.Count} x={values.Min(p=>p.X):F2}..{values.Max(p=>p.X):F2} y={values.Min(p=>p.Y):F2}..{values.Max(p=>p.Y):F2} maxStep={steps.Max():F2}");
                    bool Mid(Point p)=>p.X>w*.32&&p.X<w*.68;
                    Check(values.Any(p=>Mid(p)&&p.Y>h-4)&&values.Any(p=>p.X<16)&&values.Any(p=>p.X>w-16),"Bottom plus left and right turns");
                    Check(values.Any(p=>Mid(p)&&p.Y<4)==capsule,"Only the closed capsule crosses the top");
                    Check(steps.Max()<w*.18&&steps.Count(d=>d>0)>values.Count*.42,"Continuous sweep without seam jumps");
                }
            }
            Each(n=>n.peek=true);Redraw();
            Check(All(n=>n.shape==Shape.Peek&&n.glint.ClosedTrack==capsule),"Hover follows shape");
            Each(n=>{n.peek=false;n.desktop=Desktop.Slim;});Redraw();
            Check(All(n=>n.shape==Shape.Bar&&n.glint.IsVisible&&n.glint.CoreWidth<n.glint.ActualHeight*.5),"Thin strip uses reduced width");
            Each(n=>n.desktop=Desktop.Full);Redraw();
            Check(All(n=>!n.glint.IsVisible&&!n.glint.Moving),"Fullscreen releases running effects");
            Each(n=>n.desktop=Desktop.Normal);Redraw();
            Check(All(n=>n.glint.IsVisible),"Pending state survives fullscreen");
        }
        Acknowledge(ChatApp.WeChat);Redraw();
        Check(All(n=>!n.glint.IsVisible&&!n.glint.Moving),"Opening the client stops the effect");
        other.Open(View.Settings);Redraw();
        foreach(int next in new[]{2,0,1}){
            Click("跑马灯亮度");
            Check(All(n=>n.glint.Brightness==next&&n.glint.IsVisible)&&other.glint.ClosedTrack,"Both displays preview level "+next);
        }
        var saved=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(prefs))!;
        Check(saved.LightLevel==1&&saved.Floating,"Brightness and shape persist");
        Click("预览跑马灯");
        Check(!other.opened&&All(n=>n.glint.ClosedTrack&&n.glint.IsVisible)&&!logic.HasChats,"Preview creates no fake unread item");
        previewLightUntil=Now-1;FinishLightPreview();Redraw();
        Check(All(n=>!n.glint.IsVisible&&!n.glint.Moving),"Preview expiration releases clocks");
        logic.Chat("QQ · 测试","提醒",Now);logic.Expire(Now+5000);Redraw();
        PreviewLight();previewLightUntil=Now-1;FinishLightPreview();Redraw();
        Check(All(n=>n.glint.IsVisible)&&logic.Pending.Contains(ChatApp.QQ),"Preview timeout keeps real unread items");
        Mute();Redraw();
        Check(All(n=>!n.glint.IsVisible&&!n.glint.Moving),"Do not disturb cancels existing glow");
        void State(CodexState state)=>Each(n=>{n.Agent(state);n.UpdateLayout();});
        bool Light(LightKind k)=>All(n=>n.glint.Kind==k&&n.glint.IsVisible==(k!=LightKind.Off));
        State(sample);
        Check(Light(LightKind.Off),"Quiet also mutes task lighting");
        Mute();Redraw();
        Check(Light(LightKind.Codex)&&All(n=>n.mode==Mode.Music),"Active task while music retains priority");
        var idle=sample with {Status="暂无任务",Titles=[]};
        State(idle);
        Check(Light(LightKind.Off),"Idle app does not light");
        foreach(string status in new[]{"排队中","等待响应","状态待确认"}){
            State(sample with {Status=status});
            Check(Light(LightKind.Off),"Ignore "+status);
        }
        State(sample with {Connected=false});
        Check(Light(LightKind.Off),"Offline source never shows activity");
        State(sample);
        Check(Light(LightKind.Codex)&&All(n=>n.glint.Moving==Animate),"Task starts during music without an extra draw");
        logic.Chat("微信 · 测试","提醒",Now);Redraw();
        Check(Light(LightKind.Notification),"Immediate notification priority while working");
        logic.Chat("QQ · 测试","提醒",Now);logic.Expire(Now+5000);Redraw();
        Check(Light(LightKind.Notification),"Two pending apps keep notification color");
        Acknowledge(ChatApp.WeChat);Redraw();
        Check(Light(LightKind.Notification),"Last pending app retains priority");
        State(idle);
        Check(Light(LightKind.Notification),"Task finishing cannot cancel unread");
        State(sample);
        Check(Light(LightKind.Codex)&&logic.Pending.Contains(ChatApp.QQ),"New work shows over a previous unread marker");
        State(sample with{Quota="剩余 81%"});
        Check(Light(LightKind.Codex),"Quota refresh does not transfer priority");
        Acknowledge(ChatApp.QQ);Redraw();
        Check(Light(LightKind.Codex),"Last acknowledgement restores ongoing task");
        logic.Notify("电源","",1,Now);Redraw();
        Check(Light(LightKind.Off),"System card borrows no older light");
        logic.Expire(Now+3000);Redraw();
        Check(Light(LightKind.Codex),"Temporary notification expiry restores ongoing work");
        other.Open(View.Settings);Redraw();
        var panel=other.page.Child;
        State(idle);State(sample);
        Check(Light(LightKind.Codex)&&other.page.Child==panel,"Same size settings panel refreshes light alone");
        other.Collapse();
        Each(n=>n.desktop=Desktop.Slim);Redraw();
        Check(Light(LightKind.Codex)&&All(n=>n.shape==Shape.Bar),"Task on slim strip");
        Each(n=>n.desktop=Desktop.Full);Redraw();
        Check(Light(LightKind.Off)&&All(n=>!n.glint.Moving),"Hidden tasks leave no running animations");
        Each(n=>n.desktop=Desktop.Normal);prefs.Floating=false;Redraw();
        Check(Light(LightKind.Codex)&&All(n=>!n.glint.ClosedTrack),"Task restored on waterfall");
        State(idle);
        Check(Light(LightKind.Off)&&All(n=>!n.glint.Moving),"Task completion stops clocks");
        glint.Configure(LightKind.Notification,true,1,false,Shoulder,false);UpdateLayout();
        Check(glint.IsVisible&&!glint.Moving&&glint.CoreWidth>2,"Reduced motion leaves a stationary mark");
        glint.Configure(LightKind.Off,true,1,false,Shoulder,false);
    }
}
