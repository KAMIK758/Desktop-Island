using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Text.Json;
using Forms=System.Windows.Forms;
namespace Island;
internal partial class Notch
{
    internal void PrepareDisplayCheck(){screenCheck=true;Opacity=0;}
    async Task CheckDisplays(CodexState sample,MediaInfo music,Action<string> log)
    {
        void Check(bool yes,string s){if(!yes)throw new InvalidOperationException(s);log("OK "+s);}
        static IEnumerable<DependencyObject> Items(DependencyObject obj){
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++){
                var child=VisualTreeHelper.GetChild(obj,i);yield return child;foreach(var next in Items(child))yield return next;
            }
        }
        void Click(Notch n,string text){
            n.Draw(false);n.UpdateLayout();
            var button=Items(n.shell).OfType<Button>().First(b=>Items(b).OfType<TextBlock>().Any(t=>t.Text==text));
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Check(members.Count==Forms.Screen.AllScreens.Length,"All windows created on initial launch");
        SyncDisplays(true);
        await Task.Delay(850);
        Check(members.Count==Forms.Screen.AllScreens.Length,"Window per connected monitor");
        var peers=members.ToArray();
        foreach(var n in peers){
            var monitor=n.display!;
            n.Draw(false);n.UpdateLayout();
            GetWindowRect(n.handle,out var r);
            var dpi=GetDpiForWindow(n.handle);var visual=VisualTreeHelper.GetDpi(n).PixelsPerInchX;
            var b=monitor.Bounds;
            var center=n.shell.PointToScreen(new Point(n.shell.ActualWidth/2,0));
            log($"{monitor.DeviceName} bounds={b} dpi={dpi} visual={visual} window={r.Left},{r.Top},{r.Right},{r.Bottom} center={center.X},{center.Y}");
            Check(Math.Abs(center.X-b.Left-b.Width/2.0)<=1&&Math.Abs(center.Y-b.Top)<=1,"Top center within 1 physical pixel");
            Check(Forms.Screen.FromHandle(n.handle).DeviceName==monitor.DeviceName,"Monitor assignment");
            Check(dpi>0&&Math.Abs(dpi-visual)<.2&&Math.Abs((r.Right-r.Left)-n.Width*dpi/96d)<2,"Per-monitor WPF DPI and width");
            log($"opacity={n.Opacity} active={n.IsActive} foreground={GetForegroundWindow()==n.handle} style={GetStyle(n.handle,-20):X}");
            Check(n.Opacity==0&&GetForegroundWindow()!=n.handle&&(GetStyle(n.handle,-20)&0x08000000)!=0,"Invisible without foreground focus");
            Check(n.timer==timer&&n.prefs==prefs&&n.codex==codex&&n.shelf==shelf&&n.bridge==bridge,"Shared service references");
            n.Open(View.Home);n.Draw(false);n.UpdateLayout();
            Check(n.content.ActualHeight<=n.shell.ActualHeight+2,"Unclipped panel");
            n.Collapse();
        }
        SyncDisplays(true);
        Check(peers.SequenceEqual(members),"No duplicate windows after refresh");
        var other=peers.Last();
        var idle=sample with { Status="暂无任务",Titles=[] };
        var clock=new DateTime(2026,12,26,21,15,0);
        var messages=Enumerable.Range(0,7*24).Select(i=>GreetingAt(clock.AddHours(i))).ToHashSet();
        Check(messages.Contains("你好吗？")&&messages.Contains("今天开心吗？")&&messages.SetEquals(Greetings.SelectMany(x=>x)),
            "A week of local time covers all greetings");
        string[] Words(Notch n){
            n.UpdateLayout();
            return Items(n.page).OfType<TextBlock>().Where(t=>t.ActualWidth>0).Select(t=>t.Text).ToArray();
        }
        bool Has(Notch n,params string[] labels)=>labels.All(Words(n).Contains);
        bool HasLogo(Notch n){
            n.UpdateLayout();
            var matches=Items(n.page).OfType<Image>().Where(i=>i.Source==ChatGptMark).ToArray();
            if(matches.Length!=1)return false;
            var icon=matches[0];
            var x=icon.TranslatePoint(new Point(),n.shell).X;
            return ChatGptMark.IsFrozen&&ChatGptMark.PixelWidth==256&&ChatGptMark.PixelHeight==256&&
                icon.ActualWidth==16&&icon.ActualHeight==16&&x>=0&&x<n.shell.ActualWidth/2&&
                !icon.IsHitTestVisible&&System.Windows.Automation.AutomationProperties.GetName(icon)=="ChatGPT";
        }
        bool NoLogo(Notch n)=>!Items(n.page).OfType<Image>().Any(i=>i.Source==ChatGptMark);
        void Render(CodexState state){
            Each(n=>{n.Agent(state);n.Draw(false);n.UpdateLayout();});
        }
        bool Fits(Notch n)=>n.shape==Shape.Compact&&n.shell.ActualWidth<=n.Width&&n.content.ActualWidth<=n.shell.ActualWidth+1;
        bool FullQuota(Notch n,string label){
            n.UpdateLayout();
            var text=Items(n.page).OfType<TextBlock>().SingleOrDefault(t=>t.Text==label);
            if(text==null||text.ActualWidth==0)return false;
            double x=text.TranslatePoint(new Point(),n.shell).X;
            // Check the actual formatting mode of this field. Ideal and
            // Display have different advances at the same monitor DPI.
            double WidthOf(TextFormattingMode formatting)=>new FormattedText(label,
                System.Globalization.CultureInfo.CurrentCulture,FlowDirection.LeftToRight,
                new Typeface(text.FontFamily,text.FontStyle,text.FontWeight,text.FontStretch),text.FontSize,text.Foreground,
                null,formatting,VisualTreeHelper.GetDpi(n).PixelsPerDip).Width;
            double natural=WidthOf(TextOptions.GetTextFormattingMode(text));
            var tail=text.ContentStart.GetInsertionPosition(System.Windows.Documents.LogicalDirection.Forward)
                .GetPositionAtOffset(label.Length)!.GetCharacterRect(System.Windows.Documents.LogicalDirection.Backward);
            log($"Measured quota {VisualTreeHelper.GetDpi(n).PixelsPerInchX}: rendered={text.ActualWidth:F3} text={natural:F3} previousCheck={WidthOf(TextFormattingMode.Display):F3} lastGlyphEnd={tail.Left:F3}");
            return text.ActualWidth+.5>=natural&&tail.Left>0&&tail.Left<=text.ActualWidth+.5&&x>=Shoulder&&x+text.ActualWidth<=n.shell.ActualWidth-Shoulder+1&&
                n.shell.ActualWidth<=n.Width&&n.content.ActualWidth<=n.shell.ActualWidth+1;
        }
        foreach(bool floating in new[]{false,true}){
            prefs.Floating=floating;
            RefreshGreeting(clock);
            var dual=sample with {Titles=[new string('宽',52)],Quota="上次 · 5 小时剩余 99.9%",WeekQuota="上次 · 本周剩余 99.9%",
                QuotaDetail="5 小时剩余 99.9% · 12/27 15:00 重置\n本周剩余 99.9% · 01/02 17:25 重置\n上次记录 · 12/27 10:30 · 等待刷新"};
            Render(dual);
            Check(peers.All(n=>Fits(n)&&FullQuota(n,dual.Quota)&&!Has(n,dual.WeekQuota)),$"Only five hours in compact, floating={floating}");
            Render(dual with {Status="暂无任务",Titles=[]});
            Check(peers.All(n=>Fits(n)&&FullQuota(n,dual.Quota)&&Has(n,greeting)&&!Has(n,dual.WeekQuota)),"Greeting with five hours alone");
            logic.Chat("微信 · 测试","消息",Now);logic.Chat("QQ · 测试","消息",Now);logic.Expire(Now+5100);
            Render(dual);
            Check(peers.All(n=>Fits(n)&&FullQuota(n,dual.Quota)&&!Has(n,dual.WeekQuota)),"Five hours and both unread icons fit");
            logic.Clear();
            foreach(var n in peers){
                n.peek=true;n.Draw(false);
                Check(FullQuota(n,dual.Quota)&&FullQuota(n,dual.WeekQuota)&&Has(n,"18°C"),"Dual quota and weather on hover");
                var marks=Items(n.page).OfType<TextBlock>().Where(t=>t.Text==dual.Quota||t.Text==dual.WeekQuota)
                    .OrderBy(t=>t.TranslatePoint(new Point(),n.page).Y).ToArray();
                Check(marks.Length==2&&marks[0].Text==dual.Quota&&marks[1].TranslatePoint(new Point(),n.page).Y>=
                    marks[0].TranslatePoint(new Point(),n.page).Y+marks[0].ActualHeight-.5,"Five hours above week without overlap");
                n.Open(View.Home);n.Draw(false);
                Check(FullQuota(n,dual.Quota)&&!Has(n,dual.QuotaDetail)&&!Has(n,"上次记录"),
                    "Panel keeps the primary quota without a record block");
                n.Collapse();
            }
            Render(sample);
            Check(peers.All(n=>Fits(n)&&HasLogo(n)&&n.glint.Kind==LightKind.Codex),
                $"ChatGPT logo with active Codex light, floating={floating}");
            Render(idle);
            Check(peers.All(HasLogo),$"One ChatGPT icon on the left while idle, floating={floating}");
            Check(peers.All(n=>Fits(n)&&Has(n,greeting,sample.Quota)&&!Has(n,"暂无 Codex 任务")&&n.glint.Kind==LightKind.Off),
                $"Idle compact greeting, quota, lights off, floating={floating}");
            var original=page.Child;
            RefreshGreeting(clock.AddMinutes(44));
            Check(page.Child==original,"No redraw in the same hour");
            RefreshGreeting(clock.AddHours(1));
            Check(greeting!=GreetingAt(clock)&&peers.All(n=>Has(n,greeting,sample.Quota)),"Hourly greeting synced across displays");
            other.peek=true;other.Draw(false);
            Check(HasLogo(other),"ChatGPT icon on preview");
            Check(Has(other,"暂无 Codex 任务",sample.Quota)&&!Has(other,greeting),"Hover retains explicit idle status");
            other.Open(View.Home);other.Draw(false);
            Check(HasLogo(other),"Single ChatGPT icon on expanded home");
            var idleLabel=Items(other.page).OfType<TextBlock>().Single(t=>t.Text=="暂无 Codex 任务");
            var mark=Items(other.page).OfType<Image>().Single(i=>i.Source==ChatGptMark);
            Check(Math.Abs(idleLabel.TranslatePoint(new Point(),other.page).X-mark.TranslatePoint(new Point(),other.page).X)<=1,
                "Idle task status lines up with header icon");
            Check(Has(other,"暂无 Codex 任务",sample.Quota)&&!Has(other,greeting),"Open panel retains explicit idle status");
            other.Collapse();
            Render(idle with {Running=false,Connected=false});
            Check(peers.All(NoLogo),"No ChatGPT logo on weather view");
            Check(peers.All(n=>Fits(n)&&Has(n,greeting,"多云","18°C")&&!Has(n,sample.Quota)),"Exit switches to greeting and weather");
            var reading=prefs.Cached!;
            prefs.Cached=reading with{Code=1,Degrees=-35};
            RefreshGreeting(new DateTime(2026,12,26,5,0,0));
            Render(idle with {Running=false});
            Check(peers.All(n=>Fits(n)&&Has(n,greeting,"晴间多云","-35°C")),"Cold weather and long text fit both screens");
            prefs.Cached=reading;
        }
        prefs.Floating=false;
        Render(idle with {Connected=false});
        Check(peers.All(n=>Has(n,"任务状态暂不可用")&&!Has(n,greeting)),"No greeting for disconnected Codex");
        foreach(var state in new[]{"正在执行","等待响应","排队中","状态待确认"}){
            Render(sample with{Status=state});
            Check(peers.All(n=>!Has(n,greeting)&&Words(n).Any(t=>t.StartsWith(sample.Titles[0]))),state+" keeps task title");
        }
        Render(idle);
        Each(n=>{n.Music(music);n.Draw(false);});
        Check(peers.All(n=>{
            n.UpdateLayout();
            var icons=Items(n.page).OfType<Button>().Where(b=>b.Tag is "AppShortcut")
                .OrderBy(b=>b.TranslatePoint(new Point(),n.shell).X).ToArray();
            return icons.Length==2&&System.Windows.Automation.AutomationProperties.GetName(icons[0])=="打开播放应用"&&
                System.Windows.Automation.AutomationProperties.GetName(icons[1])=="打开 ChatGPT"&&
                FullQuota(n,idle.Quota)&&Has(n,music.Title);
        }),"Cover remains on the left, with ChatGPT and a full quota to its right");
        prefs.MusicQuota=false;Render(idle);
        Check(peers.All(n=>NoLogo(n)&&Has(n,music.Title)&&!Has(n,idle.Quota)),"Music-only setting leaves cover on its own");
        prefs.MusicQuota=true;Render(idle);
        var player=page.Child;
        RefreshGreeting(clock);
        Check(player==page.Child&&peers.All(n=>Has(n,music.Title)&&!Has(n,greeting)),"Hourly change never interrupts music");
        Each(n=>{n.Music(music with {Playing=false});n.Draw(false);});
        Check(peers.All(HasLogo),"Pause restores ChatGPT logo");
        Check(peers.All(n=>Has(n,greeting,sample.Quota)),"Pause restores current greeting");
        Each(n=>n.Music(null));
        RefreshGreeting(DateTime.Now);
        Each(n=>n.Agent(sample));
        void Joint(Notch n,string tag){
            n.Draw(false);n.UpdateLayout();
            Check(HasLogo(n),tag+" active Codex section has one ChatGPT logo");
            var shown=Items(n.page).OfType<TextBlock>().Where(t=>t.IsVisible&&t.ActualWidth>0).Select(t=>t.Text).ToHashSet();
            Check(shown.Contains("多云")&&shown.Contains("18°C")&&shown.Contains(sample.Quota)&&shown.Contains(sample.Titles[0])
                &&n.content.ActualHeight<=n.shell.ActualHeight+2&&n.content.ActualWidth<=n.shell.ActualWidth+1,tag+" weather, task and quota");
        }
        foreach(var n in peers){
            Check(n.hover.Interval==TimeSpan.FromMilliseconds(100),"100ms hover configuration");
            var timerFired=new TaskCompletionSource<double>(TaskCreationOptions.RunContinuationsAsynchronously);
            var watch=new System.Diagnostics.Stopwatch();
            void Sample(object? sender,EventArgs e)=>timerFired.TrySetResult(watch.Elapsed.TotalMilliseconds);
            n.hover.Tick+=Sample;
            watch.Start();n.hover.Start();
            var ms=await timerFired.Task.WaitAsync(TimeSpan.FromSeconds(3));
            n.hover.Tick-=Sample;
            log($"Hover dispatcher {n.display!.DeviceName}: {ms:F1} ms");
            Check(!n.hover.IsEnabled,"One-shot hover timer");
            n.peek=true;Joint(n,"Hover");
            n.Open(View.Home);Joint(n,"Click");
            Check(n.lift.Y==8&&n.currentOutline.Round==1,"Rounded floating panel in both styles");
            n.Collapse();
        }
        Check(peers.All(n=>!n.prefs.Floating),"Waterfall is the default");
        other.Open(View.Settings);Click(other,"瀑布刘海");other.Collapse();
        Each(n=>{n.Music(music);n.Agent(sample);n.Draw(false);n.UpdateLayout();});
        Check(peers.All(n=>n.mode==Mode.Music&&n.shape==Shape.Compact&&n.currentOutline.Round==1&&n.lift.Y==8),"Shared capsule style");
        var restore=JsonSerializer.Deserialize<Preferences>(JsonSerializer.Serialize(prefs))!;
        Check(restore.Floating,"Capsule style persisted across preference roundtrip");
        other.Open(View.Settings);Click(other,"胶囊刘海");other.Collapse();
        Each(n=>{n.Draw(false);n.UpdateLayout();});
        Check(peers.All(n=>n.currentOutline.Round==0&&n.lift.Y==0),"Restore waterfall on both displays");
        if(other!=this){
            other.desktop=Desktop.Full;other.Draw(false);
            Check(other.shape==Shape.Hidden&&shape==Shape.Compact,"Independent monitor hiding");
        }
        Notify("微信 · 测试","合并",0);Notify("已接通电源","",1);
        Check(peers.All(n=>n.shape==Shape.Alerts&&n.logic.Message?.Count==1&&n.logic.Status!=null),"Single merged event on each screen");
        logic.Clear();Each(n=>n.Draw(false));
        Check(peers.All(n=>n.mode==Mode.Music),"Restore automatic mode after alert");
        other.desktop=Desktop.Slim;other.Draw(false);Check(other.shape==Shape.Bar,"Slim in maximized mode");
        prefs.MaxSlim=false;other.Draw(false);Check(other.shape==Shape.Compact,"Show summary when maximized");
        other.desktop=Desktop.Normal;other.Open(View.Home);
        Check(peers.All(n=>n.mode==Mode.Music),"Return to automatic mode");
        Joint(other,"Music");
        var cached=prefs.Cached!;
        prefs.Cached=cached with{Degrees=21};WeatherChanged();other.UpdateLayout();
        Check(Items(other.page).OfType<TextBlock>().Any(t=>t.Text=="21°C"),"Weather refreshed while music and Codex visible");
        prefs.Cached=cached;WeatherChanged();
        other.Go(View.Messages);other.Draw(false);other.UpdateLayout();
        Check(other.content.ActualHeight<=other.shell.ActualHeight+2,"Notification settings page");
        other.Collapse();
        prefs.MessagesEnabled=true;
        SetupFallback();
        log($"Windows hook registration shell={shellListening} WeChatProcessHooks={bannerHooks.Count}");
        Check(shellListening||bannerHooks.Count>0,"At least one supported Windows signal");
        StopFallback();
        Check(!shellListening&&bannerHooks.Count==0,"Clean unregister");

        Check(BannerCandidate("Qt51514QWindowIcon",8,320,100,12,10,880),"Positive banner geometry");
        Check(!BannerCandidate("Qt51514QWindowIcon",0x100,1188,760,10,10,50)&&!BannerCandidate("Qt51514QWindowIcon",8,174,198,5,12,500),"Reject conversation and tray panels");
        var pending=QueueFallback(true);
        ReceiveMessage("微信 · 测试","内容");
        await pending;
        Check(logic.Message?.Count==1&&logic.Message.Body=="内容","Real toast takes priority over pending hint");
        lastNative=-10000;logic.Clear();await QueueFallback(false);
        Check(logic.Message is {Count:1,Generic:true,Title:"微信 · 有新消息",Body:"点击打开微信查看"},"Hint only without toast");
        logic.PauseChats(true,Now-1000);
        logic.PauseChats(false,Now);Schedule();
        Check(fallbackNotice==logic.Message&&fallbackNotice!=null,"Late toast still targets original hint after hover");
        ReceiveMessage("微信 · 测试","后到的内容");
        Check(logic.Messages.Count==1&&logic.Message?.Count==1&&logic.Message.Body=="后到的内容","Late toast replaces hint");
        prefs.Body=false;logic.Clear();ReceiveMessage("微信 · 测试","不显示");
        Check(logic.Message?.Body=="","Body preview off");
        other.Mute();ReceiveMessage("微信 · 测试","静音");await QueueFallback(true);
        Check(!logic.Alerts&&members.All(n=>n.prefs.Dnd),"DND shared across screens");
        other.Mute();prefs.MessagesEnabled=false;ReceiveMessage("微信 · 测试","禁用");
        Check(!logic.Alerts,"Messages disabled");
        if(other!=this){
            other.Close();Check(members.Count==peers.Length-1,"Remove auxiliary window");
            SyncDisplays(true);await Task.Delay(400);
            Check(members.Count==peers.Length&&members.Last()!=other,"Recreate auxiliary window");
        }
    }
}
