using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Automation;
namespace Island;

internal partial class Notch
{
    internal static Notch StateProbe()=>new(true,false,null,null,
        System.IO.Path.Combine(Environment.CurrentDirectory,"reports","state-fixture","clock.json"));
    void CheckRestore(string phase,Action<string> log){
        void Check(bool value,string title){if(!value)throw new InvalidOperationException(title);log("OK "+title);}
        void Click(string name){
            UpdateLayout();
            TestTree(page).OfType<Button>().First(b=>TestTree(b).OfType<TextBlock>().Any(t=>t.Text==name))
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        Check(test&&sampleFile!=null,"Isolated process "+Environment.ProcessId);
        Open(View.Tools);Draw(false);
        if(phase=="state-write"){
            if(timer.Active)Click("取消");
            minutes="17";Draw(false);
            Click("开始");
            Check(timer.Active&&timer.End>DateTimeOffset.Now.AddMinutes(16),"Started a 17 minute timer");
            SetQuiet(true,15);
            logic.Quiet=false;
            logic.Chat("微信 · 不应落盘","仅本机样例",Now);
            shelf.Files.Add("不应落盘.txt");
            Save();
        }else{
            Check(!logic.Recent.Any()&&shelf.Files.Count==0,"Nothing sensitive persisted across launch");
            if(phase=="state-pause"){
                Check(prefs.Dnd&&logic.Quiet&&prefs.QuietUntil>DateTimeOffset.Now.AddMinutes(12),"Timed quiet and its deadline were restored");
                Check(timer.End==prefs.SavedTimer?.End&&timer.End>DateTimeOffset.Now.AddMinutes(14)&&timer.Left(DateTimeOffset.Now)<TimeSpan.FromMinutes(17),"Running deadline restored");
                Click("暂停");Mute();
                Check(timer.Active&&timer.End==null&&!prefs.Dnd,"Paused timer and cancelled timed quiet");
            }else if(phase=="state-resume"){
                Check(!prefs.Dnd&&prefs.QuietUntil==null,"Quiet cancellation survived another launch");
                Check(timer.Active&&timer.End==null&&timer.Left(DateTimeOffset.Now).TotalMilliseconds==prefs.SavedTimer?.HeldMilliseconds,"Pause restored at saved duration");
                Click("继续");Check(timer.End>DateTimeOffset.Now,"Resumed from restored duration");
                Click("取消");Check(!timer.Active,"Cancelled after resume");
            }else Check(!timer.Active&&!prefs.Dnd&&prefs.SavedTimer==null,"Cancelled timer stayed cancelled");
        }
        var json=File.ReadAllText(sampleFile!);
        Check(!json.Contains("不应落盘")&&!json.Contains("仅本机样例")&&!json.Contains("Recent")&&!json.Contains("Files")&&!json.Contains(".txt"),"State file contains no chat, shelf path or history");
    }
    async Task CheckUpgrade(CodexState sample,MediaInfo music,string dir,Action<string> log){
        var failures=new List<string>();
        void Expect(bool ok,string title){
            if(!ok)failures.Add(title);
            log((ok?"OK ":"FAIL ")+title);
        }
        await Task.Delay(80);
        var alerts=new Logic();
        alerts.Chat("微信 · 晨晨","测试",100);
        // Use fixed clocks so a restart is an actual JSON round trip, never a user-settings write.
        var clock=new DateTimeOffset(2026,12,27,14,0,0,TimeSpan.FromHours(8));
        Preferences ReadBack(Preferences src)=>System.Text.Json.JsonSerializer.Deserialize<Preferences>(System.Text.Json.JsonSerializer.Serialize(src))!;
        var local=new Preferences();
        Expect(!local.SmartDisplays,"Full notices on every screen by default");
        Expect(local.MusicQuota&&System.Text.Json.JsonSerializer.Deserialize<Preferences>("{}")!.MusicQuota,"Music coexistence is enabled for new and existing profiles");
        local.MusicQuota=false;
        Expect(!ReadBack(local).MusicQuota,"Music quota opt-out survives a JSON round trip");
        local.SmartDisplays=true;
        var countdown=new Countdown();
        countdown.Start(TimeSpan.FromMinutes(8),clock);
        local.SavedTimer=countdown.Snapshot();
        var restored=new Countdown();
        restored.Restore(ReadBack(local).SavedTimer,clock.AddMinutes(2));
        Expect(restored.Display(clock.AddMinutes(2))=="06:00"&&ReadBack(local).SmartDisplays,"Restore running countdown and smart mode");
        restored.Toggle(clock.AddMinutes(3));
        local.SavedTimer=restored.Snapshot();
        restored=new Countdown();restored.Restore(ReadBack(local).SavedTimer,clock.AddDays(1));
        Expect(restored.Active&&restored.End==null&&restored.Display(clock.AddDays(1))=="05:00","Pause survives restart without drift");
        restored.Toggle(clock.AddDays(1));
        var old=restored.Snapshot();
        restored.Restore(old,clock.AddDays(2));
        Expect(!restored.Active&&restored.Snapshot()==null,"Expired countdown does not produce a stale alert");
        restored.Restore(new(null,1000000000),clock);
        Expect(!restored.Active,"Invalid saved duration is ignored");
        foreach(int duration in new[]{15,30,60}){
            local.SetQuiet(true,duration,clock);
            var copy=ReadBack(local);
            Expect(copy.Dnd&&!copy.EndQuietIfDue(clock.AddMinutes(duration).AddSeconds(-1))&&copy.EndQuietIfDue(clock.AddMinutes(duration))&&!copy.Dnd&&copy.QuietUntil==null,"Timed quiet survives restart and releases at "+duration);
        }
        local.SetQuiet(true,0,clock);
        Expect(!local.EndQuietIfDue(clock.AddYears(1))&&local.Dnd,"Manual quiet stays manual");
        var prior=alerts.Chat("微信 · 待补全","",101,true);
        alerts.Notify("倒计时结束","",3,102);
        alerts.Chat("微信 · 晨晨","已补全",103,replace:prior);
        Expect(alerts.Recent.Count==3&&alerts.Recent[0].Light==LightKind.Timer&&alerts.Recent[1].Body=="已补全","Enrich old history in place without duplicates");
        alerts.Chat("QQ · 本地测试","忽略",104,demo:true);
        alerts.Quiet=true;alerts.Notify("勿扰","",3,105);alerts.Quiet=false;
        Expect(alerts.Recent.Count==3,"No demo data or muted events in history");
        for(int i=0;i<12;i++)alerts.Chat("微信 · 晨晨","第"+i+"条",110+i);
        Expect(alerts.Recent.Count==10&&alerts.Recent[0].Body=="第11条"&&alerts.Recent[9].Body=="第2条","Last ten individual messages in chronological order");
        alerts.ClearChats();
        Expect(alerts.Recent.Count==0,"Removing message access purges recent chat data");
        Expect(!System.Text.Json.JsonSerializer.Serialize(local).Contains("晨晨"),"No message data in preferences");
        await ExerciseUpgrade(sample,music,dir,Expect);
        if(failures.Count!=0)throw new Exception(string.Join(", ",failures));
    }
    static IEnumerable<DependencyObject> TestTree(DependencyObject obj){
        yield return obj;
        for(int i=0;i<VisualTreeHelper.GetChildrenCount(obj);i++)
            foreach(var child in TestTree(VisualTreeHelper.GetChild(obj,i)))yield return child;
    }
    async Task ExerciseUpgrade(CodexState sample,MediaInfo music,string dir,Action<bool,string> Expect){
        var other=members.Last();
        void Redraw(){Each(n=>{n.Draw(false);n.UpdateLayout();});}
        bool Has(DependencyObject root,string label)=>TestTree(root).OfType<TextBlock>().Any(x=>x.Text.Contains(label));
        Button Find(DependencyObject root,string label)=>TestTree(root).OfType<Button>().First(b=>AutomationProperties.GetName(b)==label);
        void Click(DependencyObject root,string label)=>Find(root,label).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        void Right(FrameworkElement item){
            item.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){RoutedEvent=Mouse.PreviewMouseDownEvent,Source=item});
        }
        async Task Capture(Notch n,string name){
            n.Draw(false);n.UpdateLayout();await Task.Delay(90);n.UpdateLayout();
            var offset=n.shell.TranslatePoint(new Point(),n);
            double w=n.shell.ActualWidth,h=n.shell.ActualHeight;
            Expect(w<=n.Width+1&&h<=n.Height-6&&n.content.ActualHeight<=h+2&&n.content.ActualWidth<=w+1,$"{name} {w:F0} x {h:F0} fits");
            var bitmap=new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(w*2),(int)Math.Ceiling(h*2+36),192,192,PixelFormats.Pbgra32);
            var dv=new DrawingVisual();
            using(var dc=dv.RenderOpen()){
                var rect=new Rect(0,0,w,h+18);
                dc.DrawRectangle(new LinearGradientBrush(Color.FromRgb(127,167,208),Color.FromRgb(242,206,178),15),null,rect);
                dc.DrawRectangle(new VisualBrush((Visual)n.Content){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(offset.X,offset.Y-7,w,h+18)},null,rect);
            }
            bitmap.Render(dv);var png=new System.Windows.Media.Imaging.PngBitmapEncoder();
            png.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bitmap));
            using var file=File.Create(System.IO.Path.Combine(dir,name+".png"));png.Save(file);
        }
        Expect(members.Count>=2,"Mixed monitor test has two peers");
        prefs.MessagesEnabled=true;prefs.Body=true;prefs.Floating=true;
        await LoadApps();
        if(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall\QQ","DisplayIcon",null) is string icon&&
            File.Exists(icon.Split(',')[0].Trim('"')))
            Expect(chatApps.GetValueOrDefault(ChatApp.QQ)?.Icon!=null,"Installed QQ supplies its own icon with the application closed");
        ReceiveMessage("微信 · 小林","明天一起核对图纸。");Redraw();
        Expect(members.All(n=>Has(n.notices,"核对图纸")),"Default mode shows messages on both monitors");
        var original=Find(notices,"打开微信");
        original.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent,Source=original});
        ReceiveMessage("QQ · 设计小组","样件收到。");UpdateLayout();
        Expect(LockedNotices&&ReferenceEquals(original,Find(notices,"打开微信"))&&logic.CurrentCard.Chat?.App==ChatApp.QQ,"Hover holds exactly the same button while the latest alert drives the light");
        original.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseLeaveEvent,Source=original});
        await Task.Delay(80);UpdateLayout();
        Expect(!LockedNotices&&TestTree(notices).OfType<Button>().First() is {} b&&AutomationProperties.GetName(b)=="打开QQ","Pointer exit restores latest-first order");
        prefs.SmartDisplays=true;RouteDetails(this);Redraw();
        Expect(Has(notices,"样件")&&!Has(other.notices,"样件")&&!Has(other.notices,"小林")&&other.glint.Kind==LightKind.Notification,"Only pointer display has names and bodies");
        await Capture(this,"smart-full");await Capture(other,"smart-icon");
        RouteDetails(other);Redraw();
        Expect(!Has(notices,"样件")&&Has(other.notices,"样件"),"Privacy follows pointer when it changes displays");
        Right(Find(other.notices,"打开QQ"));Redraw();
        Expect(logic.Messages.Count==1&&logic.Message?.App==ChatApp.WeChat&&!other.opened,"Right click dismisses just QQ without opening settings");
        logic.Expire(Now+6000);Redraw();
        Right(Find(page,"打开微信"));Redraw();
        Expect(!logic.HasChats&&logic.Recent.Count==2&&!opened&&glint.Kind==LightKind.Off,"Right click on an unread icon preserves history");
        prefs.SmartDisplays=false;RouteDetails(this);
        Notify("Codex 任务完成","装配图检查",4);logic.Remind(BreakType.Water,Now);logic.Expire(Now+10000);Redraw();
        Open(View.Home);Redraw();Click(page,"最近通知");Redraw();
        Expect(Has(page,"样件")&&Has(page,"装配图")&&Has(page,"喝"),"Review messages, task and wellness events together");
        await Capture(this,"history");
        Click(page,"清空通知记录");Redraw();
        Expect(logic.Recent.Count==0&&!Has(page,"小林"),"Clear history");
        startup="已关闭";Go(View.Settings);Redraw();
        await Capture(this,"settings-default");
        Click(page,"智能双屏提醒");Redraw();
        Expect(prefs.SmartDisplays,"Smart notification option can be switched on");
        await Capture(this,"settings");
        Click(page,"智能双屏提醒");Redraw();
        Click(page,"定时勿扰");Redraw();Click(page,"勿扰 30 分钟");Redraw();
        Expect(logic.Quiet&&prefs.QuietUntil>DateTimeOffset.Now.AddMinutes(29),"Timed quiet immediately suppresses alerts");
        await Capture(this,"quiet");
        EndTimedQuiet(DateTimeOffset.Now.AddMinutes(31));
        Expect(!logic.Quiet&&!prefs.Dnd&&prefs.QuietUntil==null,"Timed quiet releases without manual toggle");
        Collapse();
        var filePath=System.IO.Path.Combine(dir,"装配图示例.txt");
        File.WriteAllText(filePath,"灵动岛跨屏暂存测试");
        shelf.Add([filePath]);RefreshShelf();Redraw();
        Expect(members.All(n=>TestTree(n.page).OfType<Button>().Any(x=>AutomationProperties.GetName(x)=="打开文件暂存")),"Shared shelf shortcut appears on both monitors");
        Click(other.page,"打开文件暂存");Redraw();
        Expect(other.view==View.Shelf&&other.opened&&Has(other.page,"装配图示例"),"Secondary monitor can open file from primary");
        shelf.Finish([filePath],DragDropEffects.None);RefreshShelf();
        Expect(shelf.Files.Count==1,"Cancelled transfer keeps file");
        shelf.Finish([filePath],DragDropEffects.Copy);RefreshShelf();Redraw();
        Expect(!Has(other.page,"装配图示例")&&File.Exists(filePath)&&shelf.Files.Count==0,"Successful copy updates both screens and leaves original intact");
        other.Collapse();logic.Clear();
        await CheckUpgradeVisuals(sample,music,Capture,Expect,Redraw,Has);
    }
    async Task CheckUpgradeVisuals(CodexState sample,MediaInfo music,Func<Notch,string,Task> Capture,Action<bool,string> Expect,Action Redraw,Func<DependencyObject,string,bool> Has){
        var time=DateTimeOffset.Now;
        var example=sample with{
            Status=CodexState.InputStatus,Quota="5 小时剩余 16%",WeekQuota="本周剩余 8%",QuotaReset=time.AddMinutes(138),WeekReset=time.AddDays(2),
            QuotaDetail="5 小时剩余 16% · 15:20 重置\n本周剩余 8% · 周四 14:00 重置",
            Titles=["确认零件尺寸","整理图纸明细","生成装配说明"],
            Activities=[new(CodexState.InputStatus,time.AddMinutes(-21)),new("正在执行",time.AddSeconds(-755)),new("正在执行",time.AddMinutes(-4))]
        };
        Each(n=>n.Agent(example));Redraw();
        Expect(QuotaInk("5 小时剩余 20%",false)==Mint&&QuotaInk("本周剩余 10%",true)==Amber&&QuotaInk("5 小时剩余 9.9%",false)==Coral&&QuotaInk("上次 · 本周剩余 2%",true)==Grey,"Low quota thresholds and previous-sample tone");
        Expect(ResetIn(time.AddMinutes(138),time)=="2小时18分后重置"&&ResetIn(time.AddSeconds(-1),time)=="等待刷新","Quota countdown rolls over honestly");
        peek=true;Redraw();
        Expect(Has(page,"2 项执行")&&Has(page,"1 项等你")&&Has(page,"2小时18分")&&Has(page,"2天"),"Task breakdown and both reset countdowns on hover");
        await Capture(this,"tasks-peek");Open(View.Home);Redraw();
        Expect(Has(page,"12分")&&Has(page,"等待你操作")&&Has(page,"4分"),"Elapsed time and per-task statuses in panel");
        await Capture(this,"tasks-panel");Collapse();
        Each(n=>n.Music(music));ReceiveMessage("QQ · 设计小组","已复核。");Redraw();
        Expect(members.All(n=>n.WaitingMarker.IsVisible&&n.glint.Kind==LightKind.Notification),"Pending request marker survives a higher priority alert and music");
        await Capture(this,"waiting");
        logic.Clear();Each(n=>n.Agent(sample with {Titles=["核对结果"],Activities=[new("正在执行",time.AddMinutes(-12))]}));Redraw();
        Expect(!WaitingMarker.IsVisible,"Marker clears when work resumes");
        peek=true;Redraw();Expect(Has(page,"12分")&&TestTree(page).OfType<FrameworkElement>().Any(x=>Equals(x.Tag,"MusicTimeline")),"Playing summary shows progress and working time");
        var iconClock=TestTree(page).OfType<Button>().First(b=>Equals(b.Tag,"AppShortcut"));
        iconClock.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){RoutedEvent=Mouse.MouseEnterEvent,Source=iconClock});
        await Task.Delay(225);
        var paint=iconClock.Template.FindName("glyphs",iconClock) as ContentPresenter;
        Expect(iconClock.RenderTransform.Value.IsIdentity&&(!Animate||paint?.RenderTransform.Value.M11>1.06),"Icon hover increases scale inside its stable hit target");
        var press=new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){RoutedEvent=Mouse.PreviewMouseDownEvent,Source=iconClock};
        iconClock.RaiseEvent(press);await Task.Delay(130);
        Expect(iconClock.RenderTransform.Value.IsIdentity&&(!Animate||paint?.RenderTransform.Value.M11<.97&&paint.RenderTransform.Value.OffsetY>1),"Real press compresses artwork inside its stationary hit target");
        var track=music with{SourceAppId="Test.Player",CanSeek=true};
        Each(n=>n.Music(track));hoverView=HoverView.Player;Redraw();
        Expect(seekSurface is {IsHitTestVisible:true}&&progressFill?.Width>0,"Supported player exposes seek bar on hover");
        var requests=new List<TimeSpan>();testSeek=t=>requests.Add(t);
        await SeekTrack(track,.75);await SeekTrack(track,1.1);
        Expect(requests.SequenceEqual(new[]{TimeSpan.FromSeconds(171),music.Duration})&&!opened,"Seeks clamp and stay in preview");
        await Capture(this,"player");
        Each(n=>n.Music(track with {Title="切换为只读",CanSeek=false}));Redraw();
        await SeekTrack(track,.5);
        Expect(requests.Count==2&&seekSurface?.IsHitTestVisible==false,"Disabled or changed track cannot receive an old seek");
        Each(n=>{n.Music(null);n.Agent(new(false,"","","",[],false));});
        Open(View.Home);
        foreach(int code in new[]{0,3,75}){
            prefs.Cached=new(prefs.Place!,DateTimeOffset.Now,code,code==75?-6:18,true);Redraw();
            Expect(TestTree(page).OfType<FrameworkElement>().Any(f=>Equals(f.Tag,"WeatherMotion")),"Weather animation layer "+code);
            var motion=TestTree(page).OfType<Canvas>().First(f=>Equals(f.Tag,"WeatherMotion"));
            var transform=motion.Children.OfType<System.Windows.Shapes.Path>().Select(x=>x.RenderTransform).OfType<TranslateTransform>().FirstOrDefault();
            var glow=motion.Children.OfType<System.Windows.Shapes.Ellipse>().Select(x=>x.Fill).OfType<RadialGradientBrush>().FirstOrDefault();
            double Before()=>code==75?motion.Children.OfType<System.Windows.Shapes.Ellipse>().Select(x=>x.RenderTransform).OfType<TranslateTransform>().First().Y:code==3?transform!.X:glow!.Opacity;
            if(Animate){
                var start=Before();await Task.Delay(252);Expect(Math.Abs(start-Before())>.001,"Actual cloud, snow or halo changes for "+code);
            }
            await Capture(this,"weather-"+code);
        }
        Expect(Glass.Visibility==Visibility.Visible&&Glass.IsHitTestVisible==false,"Capsule highlight and shadow do not intercept clicks");
        Collapse();prefs.Floating=false;Redraw();
        Expect(!Glass.IsVisible,"Waterfall does not inherit floating glass");
        // Layout must still fit at each native scale with a very long chat, a
        // pointer-protected button and a packed panel. No real settings are changed.
        prefs.Floating=true;logic.Clear();Each(n=>n.Agent(example));
        prefs.Cached=prefs.Cached! with{Hourly=Enumerable.Range(1,4).Select(i=>new WeatherHour(DateTimeOffset.Now.AddHours(i),75,-7+i,false,12*i)).ToArray()};
        Each(n=>n.Music(music with{Playing=true,CanSeek=true,SourceAppId="Test.Player"}));
        foreach(var n in members){
            n.Open(View.Home);n.Draw(false);n.SetHourlyHover(true);n.Draw(false);n.UpdateLayout();
            Expect(n.hourlyOpen&&n.shell.ActualHeight+n.lift.Y<=n.Height+.5&&n.content.ActualWidth<=n.shell.ActualWidth+1,
                $"Player, hourly weather, tasks and two quotas at {VisualTreeHelper.GetDpi(n).PixelsPerInchX} dpi");
            n.Collapse();
        }
        Each(n=>n.Music(null));
        var lengthy=string.Join("\n",Enumerable.Repeat("多屏演示文本",52));
        foreach(var n in members){
            logic.Clear();ReceiveMessage("微信 · 屏幕布局测试",lengthy);
            foreach(var tab in new[]{View.Settings,View.Home,View.History,View.Messages,View.QuietHours}){
                n.Open(tab);n.Draw(false);n.UpdateLayout();
                var physicalBottom=n.shell.ActualHeight+n.lift.Y;
                Expect(physicalBottom<=n.Height-6&&n.content.ActualWidth<=n.shell.ActualWidth+1&&n.notices.Child is ScrollViewer {ScrollableHeight:>0},
                    $"Busy {tab} at {VisualTreeHelper.GetDpi(n).PixelsPerInchX} dpi height={physicalBottom:0.0}");
            }
            n.Collapse();
        }
        logic.Clear();prefs.Floating=false;
        for(int index=1;index<=11;index++)shelf.Files.Add("示例"+index);
        logic.Chat("微信 · 小林","",Now);logic.Chat("QQ · 同学","",Now);
        logic.Expire(Now+6000);
        Each(n=>n.Agent(example with{Quota="上次 · 5 小时剩余 99.9%",Titles=[new string('宽',72)],Status="正在执行",Activities=[new("正在执行",time.AddMinutes(-2))]}));
        Redraw();
        Expect(members.All(n=>n.shell.ActualWidth<=n.Width+1&&n.content.ActualWidth<=n.shell.ActualWidth+1),"Long task, two unread apps, quota, elapsed clock and file count fit compact mode");
        foreach(bool floating in new[]{true,false}){
            prefs.Floating=floating;
            Each(n=>n.Music(music with{Playing=true,Title=new string('歌',90)}));Redraw();
            foreach(var n in members){
                var title=TestTree(n.page).OfType<TextBlock>().Single(t=>t.Text==n.media!.Title);
                var quota=n.musicQuotaText!;
                Expect(title.ActualWidth>=36&&quota.ActualWidth>=quota.DesiredSize.Width-1&&n.shell.ActualWidth<=n.Width+1&&
                    n.content.ActualWidth<=n.shell.ActualWidth+1&&Has(n.page,"上次 · 5 小时剩余 99.9%")&&quota.Foreground==Grey,
                    $"Long song with full stale quota, two unread apps and shelf {floating} @ {VisualTreeHelper.GetDpi(n).PixelsPerInchX} dpi, title space {title.ActualWidth:F1}");
            }
        }
        Each(n=>n.Music(null));
        shelf.Files.Clear();logic.Clear();
        prefs.Floating=true;
        Each(n=>n.Agent(sample with{Titles=["整理装配图纸"],Activities=[new("正在执行",time.AddMinutes(-2))]}));
        Redraw();await Capture(this,"working");
        var beforeLabel=clocks[0].Label.Text;
        UpdateClocks(time.AddSeconds(5));
        Expect(clocks[0].Label.Text!=beforeLabel,"Clock advances without reloading the app");
        prefs.Floating=false;Redraw();
        ApplyCodex(sample);Redraw();
        var shortcut=TestTree(page).OfType<Button>().First(b=>Equals(b.Tag,"AppShortcut"));
        await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Loaded);
        var carrier=shortcut.Template?.FindName("glyphs",shortcut) as ContentPresenter;
        var mark=(Image)shortcut.Content;
        var pulse=mark.RenderTransform.Value;
        bool pulseOnly=Animate&&mark==breathingLogo?
            mark.RenderTransform is ScaleTransform{HasAnimatedProperties:true}&&
            pulse.M11 is >=.987 and <=1.030&&Math.Abs(pulse.M11-pulse.M22)<.0001&&
            pulse.OffsetX==0&&pulse.OffsetY==0&&mark.RenderTransformOrigin==new Point(.5,.5):pulse.IsIdentity;
        Expect(shortcut.RenderTransform.Value.IsIdentity&&pulseOnly&&
            (!Animate||carrier?.RenderTransform is TransformGroup&&carrier.RenderTransform!=mark.RenderTransform),
            "Icon animates independently of breathing and the click target");
        Notify("倒计时结束","",3);UpdateLayout();
        Expect(glint.Kind==LightKind.Timer&&(!Animate||glint.Blending),"Notification tint blends without changing priority");
        await Task.Delay(330);
        Expect(!glint.Blending&&glint.Kind==LightKind.Timer,"Transition settles on final hue");
    }
}
