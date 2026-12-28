using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Automation;
using System.Windows.Interop;
using System.Text.Json;
using Drawing=System.Drawing;
using Forms=System.Windows.Forms;

namespace Island;
internal partial class Notch
{
    bool runAlertClock;
    async Task CheckRelease(CodexState sample,Action<string> log){
        void Check(bool yes,string name){
            if(!yes)throw new InvalidOperationException(name);
            log("OK "+name);
        }
        static IEnumerable<DependencyObject> Visuals(DependencyObject node){
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(node);i++){
                var c=VisualTreeHelper.GetChild(node,i);yield return c;
                foreach(var d in Visuals(c))yield return d;
            }
        }
        void Redraw(){
            Draw(false);UpdateLayout();
            Check(content.ActualHeight<=shell.ActualHeight+2&&shell.ActualHeight+lift.Y<=Height+1&&shell.ActualWidth<=Width+1,
                "Layout "+shape+" "+view);
        }
        var old=JsonSerializer.Deserialize<Preferences>("""{"PinWeather":true,"MessagesEnabled":true,"Body":true,"Launch":["App"]}""")!;
        Check(old.Body&&old.MessagesEnabled&&old.Launch.SequenceEqual(["App"])&&!old.Floating&&!old.BannerText&&
            !JsonSerializer.Serialize(old).Contains("PinWeather"),"Upgrade ignores obsolete pin, preserves existing user choices");
        var l=new Logic();
        l.Chat("微信 · 小林","第一条",25);
        l.Chat("微信 · 小林","第二条",40);
        Check(l.Messages.Count==1&&l.Message!.Count==2&&l.Message.Body=="第二条\n第一条","Same sender, full merged payload");
        l.Chat("微信 · 小李","单独提醒",50);
        l.Chat("QQ · 小林","不同应用",65);
        Check(l.Messages.Count==3&&l.Messages[0].App==ChatApp.QQ&&l.Messages[1].Count==1,"Different app and contact unaffected");
        Check(!l.Expire(5039)&&l.Expire(5040)&&l.Messages.Count==2,"Exactly 5 seconds from most recent message");
        l.PauseChats(true,5041);l.Notify("电源","",1,5041);l.Chat("QQ · 小周","暂停时到达",5500);
        Check(l.Expire(9900)&&l.Status==null&&l.Messages.Count==3&&l.NextExpiry()==long.MaxValue,"Only chat timer paused");
        l.PauseChats(false,10041);
        Check(l.NextExpiry()==10050&&l.Expire(10050)&&l.Messages.Count==2,"Continue from remaining duration");
        l.Expire(15041);
        Check(!l.Alerts&&l.Pending.Count==2,"Only app markers retained");
        Check(l.Opened(ChatApp.QQ)&&l.Pending.Count==1&&l.Pending.Contains(ChatApp.WeChat),"Opening QQ clears only QQ");
        l.Opened(ChatApp.WeChat);Check(!l.HasChats,"Opening WeChat clears final marker");
        l.Chat("微信","一",10);l.Chat("微信","二",20);
        Check(l.Messages.Count==2,"Unknown contacts kept separate");l.Clear();
        l.Chat("微信 · 演示","预览",10,demo:true);l.Expire(5010);
        Check(!l.HasChats,"Test alert leaves no real unread state");
        var timers=new BreakTimers();
        var settings=new Preferences{StretchMinutes=5,WaterMinutes=10};
        timers.Step(settings,0,0);timers.Step(settings,200000,0);
        Check(timers.Step(settings,300000,0)==BreakType.Stretch,"First break due once");
        timers.Step(settings,510000,0);
        Check(timers.Step(settings,600000,0)==(BreakType.Water|BreakType.Stretch),"Combined reminder due");
        settings.Dnd=true;timers.Step(settings,650000,0);
        Check(timers.WaterLeft==600000&&timers.StretchLeft==300000,"DND pauses both");
        settings.Dnd=false;timers.Step(settings,750000,0);timers.Step(settings,760000,300000);
        Check(timers.WaterLeft==500000&&timers.StretchLeft==300000,"Idle pauses water and resets sitting");
        timers.Reset(settings,BreakType.Stretch,600000);
        Check(timers.StretchLeft==600000,"10 minute snooze");settings.WaterEnabled=false;
        Check(timers.Step(settings,2000000,0)==BreakType.None,"No catch-up after long sleep");
        Check(ParseBanner(["微信","小林","会议时间 15:30","第二行","关闭"],"弹窗文字") is {Title:"微信 · 小林",Body:"会议时间 15:30\n第二行"},"Visible popup fields");
        Check(ParseBanner(["微信","你有一条新消息"],"弹窗文字")==null,"Redacted popup remains generic");
        await LoadApps();
        foreach(var kind in new[]{ChatApp.WeChat,ChatApp.QQ})
            log($"{kind} installed={chatApps.ContainsKey(kind)} nativeIcon={chatApps.GetValueOrDefault(kind)?.Icon!=null}");
        await CheckSampleText(log,Check);
        prefs.Body=true;prefs.MessagesEnabled=true;prefs.BannerText=true;
        Agent(sample);Redraw();
        Check(OnIsland(new Point(Width/2,1))&&lift.Y==0&&glint.Kind==LightKind.Codex,"Waterfall at top with active Codex light");
        peek=true;Redraw();
        Check(lift.Y==0,"Waterfall preview");
        Open(View.Home);Redraw();
        bool RoundHit()=>!OnIsland(new Point(Width/2,3))&&OnIsland(new Point(Width/2,14))&&
            !OnIsland(new Point((Width-shell.ActualWidth)/2+Shoulder+1,9));
        Check(RoundHit(),"Floating panel with four rounded corners and transparent gap");
        foreach(var tab in new[]{View.Tools,View.Settings,View.Wellness,View.Messages,View.Home}){
            Go(tab);Redraw();
            Check(!Visuals(page).OfType<TextBlock>().Any(t=>t.Text.Contains("固定天气")),"No weather pin "+tab);
        }
        Collapse();prefs.Floating=true;Redraw();
        Check(RoundHit(),"Floating compact");
        peek=true;Redraw();Check(RoundHit(),"Floating hover");
        prefs.Floating=false;peek=false;
        string longText=string.Join("\n",Enumerable.Range(1,75).Select(i=>$"示例正文第 {i} 行"));
        ReceiveMessage("微信 · 演示",longText);
        ReceiveMessage("QQ · 演示","QQ 正文");Redraw();
        var actions=Visuals(notices).OfType<Button>().Select(AutomationProperties.GetName).ToArray();
        Check(actions.Contains("打开微信")&&actions.Contains("打开QQ"),"Both app-specific buttons");
        var body=Visuals(notices).OfType<TextBlock>().First(t=>t.Text==longText);
        var scroll=(ScrollViewer)notices.Child;
        Check(double.IsInfinity(body.MaxHeight)&&body.ActualHeight>1200&&scroll.ScrollableHeight>0,"No two-line truncation");
        scroll.ScrollToBottom();UpdateLayout();
        Check(scroll.VerticalOffset>0&&Math.Abs(scroll.VerticalOffset-scroll.ScrollableHeight)<2,"End of long message reachable");
        logic.Expire(Now+6000);Redraw();
        Check(glint.IsVisible&&logic.Pending.Count==2&&logic.Messages.Count==0,"Unread glow after expiry");
        Acknowledge(ChatApp.QQ);Redraw();
        Check(glint.IsVisible&&logic.Pending.Count==1&&logic.Pending.Contains(ChatApp.WeChat),"Other app pending");
        Acknowledge(ChatApp.WeChat);Redraw();Check(glint.Kind==LightKind.Codex,"Codex color restored after final app opened");
        Open(View.Settings);logic.Remind(BreakType.Stretch|BreakType.Water,Now);
        ReceiveMessage("微信 · 演示",longText);Redraw();
        logic.Clear();Collapse();
        desktop=Desktop.Normal;Redraw();
        int changes=0;SizeChangedEventHandler measured=(_,_)=>changes++;
        shell.SizeChanged+=measured;
        Open(View.Home);await Task.Delay(410);UpdateLayout();
        shell.SizeChanged-=measured;
        Check(changes<=2&&currentOutline==end&&RoundHit(),"Expanded without per-frame shell layout, changes="+changes);
        Collapse();await Task.Delay(20);Open(View.Home);await Task.Delay(30);Collapse();
        await Task.Delay(360);Check(currentOutline==end&&lift.Y==0&&frame.Opacity==1,"Interrupted rapid expand/collapse settles");
        desktop=Desktop.Full;Draw();await Task.Delay(210);
        Check(frame.Visibility==Visibility.Collapsed&&!OnIsland(new Point(Width/2,5)),"Fade to fullscreen is click-through");
        desktop=Desktop.Normal;Draw();await Task.Delay(260);
        Check(frame.Visibility==Visibility.Visible&&frame.Opacity==1,"Return from fullscreen");
        runAlertClock=true;var sw=Stopwatch.StartNew();
        ReceiveMessage("微信 · 演示","悬停计时");await Task.Delay(1100);
        logic.PauseChats(true,Now);Schedule();
        long paused=(long)sw.Elapsed.TotalMilliseconds;
        await Task.Delay(4400);
        Check(logic.Message!=null&&!expiry.IsEnabled,"Pointer pause holds a real timer beyond 5s");
        logic.PauseChats(false,Now);Schedule();
        long held=sw.ElapsedMilliseconds-paused;
        while(logic.Message!=null&&sw.ElapsedMilliseconds<held+6500)await Task.Delay(15);
        var elapsed=sw.ElapsedMilliseconds-held;
        Check(logic.Pending.Contains(ChatApp.WeChat)&&elapsed>=4980&&elapsed<5550,"Active display time ms="+elapsed);
        Acknowledge(ChatApp.WeChat);runAlertClock=false;
    }
    // A click-through, fully transparent top-level window exercises the real Win32
    // monitor enumeration path without moving or maximizing a user's applications.
    async Task CheckCover(Action<string> log){
        async Task Settled(Notch n,string step){
            // A reveal is longer than the former fixed 235 ms wait. Observe
            // the actual endpoint and allow a few compositor turns, bounded
            // by an explicit timeout even if the animation never finishes.
            var sw=System.Diagnostics.Stopwatch.StartNew();
            double duration=n.motionMs;
            do{
                await Task.Delay(10);
            }while((n.currentOutline!=n.end||n.sampledPhase!=1||
                n.shape==Shape.Hidden&&n.frame.Visibility!=Visibility.Collapsed)&&
                sw.Elapsed.TotalMilliseconds<duration+120);
            log($"COVER {step} planned={duration:F0} elapsed={sw.Elapsed.TotalMilliseconds:F1} phase={n.sampledPhase:F3} matched={n.currentOutline==n.end}");
            if(n.currentOutline!=n.end||n.sampledPhase!=1)throw new Exception("Fullscreen outline failed to finish "+step);
        }
        await Task.Delay(800);
        foreach(var n in members.ToArray()){
            var bounds=n.display!.Bounds;
            var baseline=n.Detect();var previous=GetForegroundWindow();
            var box=new Window{
                WindowStyle=WindowStyle.None,ResizeMode=ResizeMode.NoResize,
                ShowInTaskbar=false,ShowActivated=false,Topmost=true,
                Left=bounds.Left,Top=bounds.Top,Width=440,Height=310,
                IsHitTestVisible=false,AllowsTransparency=true,Background=Brushes.Transparent,Opacity=0};
            try{
                box.Show();
                var testHandle=new WindowInteropHelper(box).Handle;
                var flags=GetStyle(testHandle,-20);
                SetStyle(testHandle,-20,(flags&~(nint)0x08000080)|(nint)0x20);
                for(int pass=0;pass<2;pass++)SetWindowPos(testHandle,-1,bounds.Left,bounds.Top,bounds.Width,bounds.Height,0x10);
                await Task.Delay(80);
                GetWindowRect(testHandle,out var rect);
                var actual=n.Detect();
                log($"{n.display.DeviceName} original={baseline} positioned={rect.Left},{rect.Top},{rect.Right},{rect.Bottom} visible={IsWindowVisible(testHandle)} detected={actual}");
                if(actual!=Desktop.Full||GetForegroundWindow()==testHandle)throw new Exception("Fullscreen detector or focus");
                n.PollDesktop();
                if(n.shape!=Shape.Hidden||n.frame.IsHitTestVisible)throw new Exception("Fullscreen must release hit testing immediately");
                await Settled(n,"hide");
                if(n.shape!=Shape.Hidden||n.frame.IsHitTestVisible||n.frame.Visibility!=Visibility.Collapsed)throw new Exception("Hidden island still hit-testable");
                log("OK cover hides matching display and releases input");
                Notify("微信 · 示例","测试提醒",0);n.Draw(false);n.UpdateLayout();
                if(n.shape!=Shape.Alerts||!n.frame.IsHitTestVisible)throw new Exception("Fullscreen alert lost");
                logic.Clear();Each(o=>o.Draw(false));
                log("OK temporary fullscreen toast and restore");
            }finally{box.Close();}
            await Task.Delay(120);n.PollDesktop();await Settled(n,"show");
            log($"after={n.desktop} shape={n.shape} noActivation={GetForegroundWindow()==previous}");
            if(n.desktop!=n.Detect()||n.currentOutline!=n.end)throw new Exception("Did not settle after fullscreen");
        }
    }
    sealed class SampleNotification : Forms.Form
    {
        protected override bool ShowWithoutActivation=>true;
        public SampleNotification(){
            StartPosition=Forms.FormStartPosition.Manual;FormBorderStyle=Forms.FormBorderStyle.None;
            ShowInTaskbar=false;AutoScaleMode=Forms.AutoScaleMode.None;BackColor=Drawing.Color.White;
            SetBounds(-8100,-8100,500,160);
            var font=new Drawing.Font("Microsoft YaHei UI",27,Drawing.FontStyle.Regular,Drawing.GraphicsUnit.Pixel);
            Font=font;
            Controls.Add(new Forms.Label{Text="测试小组",Left=20,Top=12,Width=420,Height=48});
            Controls.Add(new Forms.Label{Text="周五下午开会",Left=20,Top=76,Width=420,Height=55});
        }
    }
    async Task CheckSampleText(Action<string> log,Action<bool,string> check){
        using var bmp=new Drawing.Bitmap(620,180,Drawing.Imaging.PixelFormat.Format32bppRgb);
        using(var gfx=Drawing.Graphics.FromImage(bmp)){
            gfx.Clear(Drawing.Color.White);
            using var font=new Drawing.Font("Microsoft YaHei UI",30,Drawing.FontStyle.Regular,Drawing.GraphicsUnit.Pixel);
            gfx.DrawString("小林",font,Drawing.Brushes.Black,15,8);
            gfx.DrawString("周五下午开会",font,Drawing.Brushes.Black,15,64);
            gfx.DrawString("请带上图纸",font,Drawing.Brushes.Black,15,116);
        }
        using var cts=new CancellationTokenSource(5000);
        var result=await Recognize(bmp,cts.Token);
        log("Synthetic OCR: "+string.Join("|",result));
        check(result.Length>=2&&result.Any(s=>s.Contains("图纸")),"Windows local Chinese OCR on generated sample");
        using var fixture=new SampleNotification();
        fixture.Show();await Task.Delay(120);
        var info=new BannerInfo(fixture.Handle,(uint)Environment.ProcessId,fixture.Width,fixture.Height,"local test");
        check(IdentifyBanner(info.Window,info.Process)==null,"Ordinary window rejected by production classifier");
        var labels=await Task.Run(()=>TextElements(info)).WaitAsync(TimeSpan.FromSeconds(3));
        bool accessible=labels.Any(t=>t.Contains("开会"));
        bool recognized=false;
        foreach(var flags in new uint[]{0,3}){
            using var rendered=await Task.Run(()=>RenderBanner(info,flags));
            var words=rendered==null?[]:await Recognize(rendered,cts.Token);
            log($"Generated fixture only {flags} : "+string.Join("|",words));
            if(words.Any(t=>t.Contains("开会")))recognized=true;
        }
        fixture.Close();
        log($"Local notification fixture: UIA={accessible} PrintWindow/OCR={recognized}");
        check(accessible&&recognized,"Both methods recovered text from isolated popup fixture");
    }
}
