using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Input;
using System.Windows.Threading;
using System.Windows.Controls.Primitives;
namespace Island;
internal partial class Notch
{
    readonly bool test,hostCheck;
    readonly string? sampleFile;
    readonly Preferences prefs;
    readonly WeatherService weather;
    readonly WindowsBridge bridge;
    readonly CodexSource codex;
    readonly Logic logic;
    readonly Countdown timer;
    readonly Shelf shelf;
    readonly Grid shell=new(){Background=Brushes.Transparent,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,ClipToBounds=true};
    readonly StackPanel content=Stack();
    readonly Border notices=new();
    readonly Border page=new();
    readonly DispatcherTimer leave=new(){Interval=TimeSpan.FromMilliseconds(150)};
    Shape shape;
    Desktop desktop;
    bool peek,opened,dragging;
    View view;
    MediaInfo? media;
    CodexState agent=new(false,"额度暂不可用","","正在连接",[],false);
    Mode mode=>Logic.Choose(media?.Playing==true,agent.Running);
    static bool Animate=>SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
    const double FullWidth=352;
    const double BodyLimit=470;
    const double Shoulder=11;
    long mediaAt=Now;
    TextBlock? timeText,positionText;
    Border? progressFill;
    int clipboardRequest;
    string[] clipboard=[];
    string clipStatus="";
    public Notch(bool testing,bool checkHost=false) : this(testing,checkHost,null,null) {}
    Notch(bool testing,bool checkHost,Notch? parent,System.Windows.Forms.Screen? target,string? samplePath=null)
    {
        sampleFile=testing?samplePath:null;
        test=testing;hostCheck=checkHost;leader=parent??this;display=target;
        if(parent!=null){
            prefs=parent.prefs;bridge=parent.bridge;weather=parent.weather;codex=parent.codex;
            logic=parent.logic;timer=parent.timer;shelf=parent.shelf;
            agent=parent.agent;media=parent.media;mediaAt=parent.mediaAt;
            screenCheck=parent.screenCheck;
        }else{
            weather=new();bridge=new();codex=new();logic=new();timer=new();shelf=new();
            prefs=test&&sampleFile==null?new():Preferences.Load(sampleFile);
            var now=DateTimeOffset.Now;
            timer.Restore(prefs.SavedTimer,now);
            if(prefs.EndQuietIfDue(now)||prefs.SavedTimer!=timer.Snapshot())PersistTimer();
            logic.Quiet=prefs.Dnd;breaks.Step(prefs,Now,0);
            members.Add(this);
        }
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("Theme.xaml",UriKind.Relative)});
        Title="灵动岛";
        System.Windows.Automation.AutomationProperties.SetName(this,Title);
        WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        // Symmetric transparent gutters leave the island on the monitor centerline.
        // The widest preview is 392 DIPs. Its right edge, the waterfall
        // shoulder and the third (passive) drop need 196 + 4 + 144 DIPs,
        // plus room for the split spring and fractional DPI rounding.
        Width=HostWidth;Height=HostHeight;Top=0;Left=(SystemParameters.PrimaryScreenWidth-Width)/2;
        ShowInTaskbar=false;ShowActivated=false;AllowsTransparency=true;
        Background=Brushes.Transparent;Topmost=!test;FontFamily=uiFamily;FontSize=13;Foreground=White;
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        SetupMotion();
        if(leader==this)InitRoutes();
        shell.Children.Add(content);shell.Children.Add(WaitingMarker);content.Children.Add(page);content.Children.Add(notices);
        content.HorizontalAlignment=HorizontalAlignment.Center;content.VerticalAlignment=VerticalAlignment.Top;
        frame.SizeChanged+=(_,_)=>PaintOutline(sampledPhase);
        SetupHover();
        shell.PreviewMouseLeftButtonDown+=(_,_)=>{
            // A file hover opens a drop target without taking focus. A later click
            // must still opt into keyboard focus before opening Win+V or a text box.
            if(!test&&opened&&!modal&&!dragging&&GetForegroundWindow()!=handle)FocusIsland();
        };
        shell.MouseLeftButtonDown+=(_,e)=>{if(!opened){Open(logic.CurrentCard.Info?.Title==TipTitle?View.Messages:View.Home);e.Handled=true;}};
        shell.MouseRightButtonDown+=(_,e)=>{if(!opened){Open(View.Settings);e.Handled=true;}};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){if(scrubbing)CancelScrub();else Collapse();e.Handled=true;}};
        Deactivated+=(_,_)=>{if(!test&&!dragging&&!modal&&opened)Collapse();};
        SetupFileHover();
        tick.Tick+=(_,_)=>Tick();
        expiry.Tick+=(_,_)=>{expiry.Stop();SyncMessagePause();if(logic.Expire(Now))Each(n=>n.Draw(true,true));Schedule();};
        SourceInitialized+=(_,_)=>StartHost();
        if(this==leader)Loaded+=QueueMotionPrimer;
        Closed+=(_,_)=>{leave.Stop();ResetPanelLeave();StopHost();};
    }
    void Draw(bool motion=true,bool alertsOnly=false)
    {
        if(closing)return;
        long requested=System.Diagnostics.Stopwatch.GetTimestamp();
        var prev=shape;
        enteringApps=motion&&Animate?PendingMask&~pendingMask:0;
        if(!logic.Alerts||logic.Quiet||!DetailHere)ReleaseHold();
        shape=logic.Select(desktop==Desktop.Slim&&(!UseSlim||PreviewingLight)?Desktop.Normal:desktop,opened,peek);
        bool reuse=alertsOnly&&prev==shape&&(shape==Shape.Peek||shape==Shape.Panel&&view!=View.History);
        if(!reuse){
            RememberPanelViewport();
            CaptureNavigation(prev,motion);
            EndTrackChange();
            ClearDropFlight();shelfBadge=displayNote=null;
            PrepareNumbers(prev,motion);
            CapturePlayback(motion&&prev==shape);
            summaryPending=false;
            pendingHost=null;
            PrepareContentFade(prev,motion);
        }else if(pendingMask!=PendingMask)RefreshPendingHost();
        if(shape!=Shape.Peek){HideChoiceFeedback();ResetPreview();}
        double pad=(prefs.Floating||shape==Shape.Panel)&&shape is not (Shape.Bar or Shape.Hidden)?2:0;
        content.Margin=new Thickness(0,pad,0,pad);
        shell.Cursor=opened?Cursors.Arrow:Cursors.Hand;
        pendingMask=PendingMask;
        if(!reuse){
            ResetHourlyView();
            // Release the disconnected visual tree on departure, even if
            // the next state is fullscreen. Keep only numeric scroll state.
            RememberFavorites();
            receiveText=watchText=quietLabel=untilLabel=stretchClock=waterClock=null;
            StopBreathing();
            favoriteCells=null;
            musicQuotaText=null;musicLogo=taskMark=null;artistSlot=null;durationText=null;
            songParts.Clear();clocks.Clear();
            ReleaseSeek();
            progressFill=null;positionText=null;timeText=null;taskRows=null;
        }
        if(shape==Shape.Hidden){
            // Keep the existing compact content while it recedes, without retaining alerts.
            notices.Child=null;
            if(prev is not (Shape.Hidden or Shape.Compact or Shape.Peek))page.Child=null;
            Resize(70,5,motion,requested);return;
        }
        if(!reuse){
            page.Child=shape switch {
                Shape.Panel=>Panel(),Shape.Peek=>Preview(),Shape.Compact=>Compact(),_=>null
            };
        }
        if(shape==Shape.Bar){
            notices.Child=null;
            Resize(70,prefs.Floating?7:5,motion,requested);return;
        }
        // Keep a card already under the pointer where it is. A notice that
        // arrives *during* a preview grows down, preserving the original hit targets.
        bool above=(shape==Shape.Alerts||shape==Shape.Peek&&!previewPlayer&&!previewApps&&
            (prev==Shape.Alerts||prev==Shape.Peek&&content.Children[0]==notices&&notices.Child!=null))
            &&logic.Alerts&&!logic.Quiet;
        if(above!=(content.Children[0]==notices)){
            content.Children.Remove(notices);content.Children.Insert(above?0:1,notices);
        }
        MeasureIsland(motion,prev==shape||prev is Shape.Peek or Shape.Alerts&&shape is Shape.Peek or Shape.Alerts,requested,false);
    }
    void MeasureIsland(bool motion,bool sameSurface,long requested,bool layoutOnly){
        double pad=content.Margin.Top;
        var free=new Size(double.PositiveInfinity,double.PositiveInfinity);
        bool show=logic.Alerts&&!logic.Quiet&&shape is Shape.Alerts or Shape.Panel or Shape.Peek;
        var crowded=show&&logic.Message!=null;
        if(taskRows!=null)taskRows.MaxHeight=crowded?78:126;
        page.Child?.Measure(free);
        double budget=capacity-20-pad*2;
        FitPanel(budget-(show?48:0),free);
        // A monitor reflow or incoming notice can shorten the viewport
        // while the user is already reading a forecast.
        if(hourlyOpen&&forecast is {} strip)QueueForecastFit(strip);
        var main=page.Child?.DesiredSize??default;
        double noticeHeight=Math.Max(48,budget-main.Height);
        if(!layoutOnly)RenderNotices(show,noticeHeight,sameSurface,motion);
        else if(notices.Child is ScrollViewer list)list.MaxHeight=noticeHeight;
        notices.Child?.Measure(free);
        var extra=notices.Child?.DesiredSize??default;
        var size=new Size(Math.Max(main.Width,extra.Width),main.Height+extra.Height);
        double w=Math.Max(size.Width,shape==Shape.Compact?124:0),h=size.Height+pad*2;
        if(layoutOnly&&Math.Ceiling(w)+2*Shoulder==end.Width&&Math.Ceiling(h)==end.Height)return;
        // A work-area change can shorten a panel mid-flight. Keep following
        // the current position and velocity without replaying the page.
        bool retarget=layoutOnly&&sampledPhase<1&&start!=end;
        PlaceFooter((sameSurface&&motion)||retarget,main.Height,extra.Height,Math.Ceiling(h));
        Resize(w,h,motion||retarget,requested);
    }
    void Open(View which)
    {
        if(closing||leader.snipping)return;
        Each(n=>{if(n!=this&&n.opened&&!n.modal&&!n.dragging)n.CollapseCore(false);});
        opened=true;peek=false;hover.Stop();leave.Stop();
        ResetPanelLeave();
        panelVisited=surface.IsMouseOver;
        if(!test)FocusIsland();
        Go(which);
    }
    void FocusIsland(){
        if(GetForegroundWindow()!=handle)previous=GetForegroundWindow();
        SetStyle(handle,-20,GetStyle(handle,-20)&~(nint)0x08000000);
        SetWindowPos(handle,-1,0,0,0,0,0x13);
        SetForegroundWindow(handle);Activate();Focus();
        outsideDown=MouseDownAnywhere();
    }
    void ResetClipboard(){clipboardRequest++;clipboard=[];clipStatus="";}
    void Go(View which)
    {
        ResetClipboard();view=which;
        if(which==View.History)leader.RefreshRoute();
        if(view==View.Clipboard){clipStatus="正在读取 Windows 剪贴板…";_=ReadClipboard();}
        Draw();
    }
    void Collapse()=>CollapseCore(true);
    void CollapseCore(bool restore)
    {
        opened=false;dragOpen=receivingDrop=false;peek=false;hover.Stop();leave.Stop();
        ResetPanelLeave();
        ResetClipboard();
        if(!test){
            SetStyle(handle,-20,GetStyle(handle,-20)|0x08000000);
            if(restore&&GetForegroundWindow()==handle&&previous!=0&&!IsIconic(previous)&&!MouseDownAnywhere())SetForegroundWindow(previous);
            previous=0;desktop=InspectDesktop(out maxOwner);
        }
        Draw();
    }
    void Music(MediaInfo? m)
    {
        var old=media;media=m;mediaAt=Now;
        if(m!=null&&old!=null&&old.Title==m.Title&&old.Artist==m.Artist&&old.Duration==m.Duration&&old.Playing==m.Playing&&old.CanSeek==m.CanSeek&&old.CanToggle==m.CanToggle&&old.CanNext==m.CanNext&&old.CanPrevious==m.CanPrevious&&old.Cover==m.Cover&&old.SourceAppId==m.SourceAppId){UpdateProgress();return;}
        if(old!=null&&m!=null&&UpdateTrack(old,m))return;
        if(!previewApps&&(!opened||view is View.Home or View.Player or View.Tools))Draw();
    }
    const string WaitTitle="Codex 等待你操作";
    void ApplyCodex(CodexState next){
        if(agent.Connected&&(!next.Connected||!ReferenceEquals(agent.Scope,next.Scope))){
            // Cross-account redraws bypass the normal pointer grace and fade.
            // A held message row or hidden compact page can still contain A.
            logic.ForgetTasks();
            if(next.Working)logic.WorkStarted();
            Each(n=>{
                n.agent=next;
                n.checkAt=n.checkOrder=0;
                n.checkmarkClock?.Stop();
                n.ReleaseHold();
                n.StopContentFade();
                n.Draw(false);
                if(n.shape==Shape.Hidden)n.page.Child=null;
            });
            if(next.NeedsInput)Notify(WaitTitle,"",5);
            Schedule();
            return;
        }
        bool prompt=next.NeedsInput&&(!agent.NeedsInput||agent.Titles[0]!=next.Titles[0]);
        bool clear=!next.NeedsInput&&logic.Status?.Title==WaitTitle;
        if(clear)logic.Status=null;
        Each(n=>n.Agent(next));
        if(prompt)Notify(WaitTitle,"",5);
        else if(clear){Each(n=>n.Draw(true,true));Schedule();}
    }
    void Agent(CodexState s)
    {
        if(this==leader&&s.Working&&!agent.Working)logic.WorkStarted();
        agent=s;
        if(SummaryVisible||(!opened&&!peek&&mode!=Mode.Music))RefreshSummary();
        else if(shape==Shape.Compact&&mode==Mode.Music)UpdateMusicQuota();
        else SyncLight();
    }
    bool summaryPending;
    long summaryFirstDeferred;
    void RefreshSummary(){
        // Keep a pressed button or slider alive through an unrelated background
        // refresh. Also give an approaching pointer one short grace interval.
        bool near=(opened||peek)&&page.IsMouseOver;
        if(scrubbing||page.IsMouseCaptureWithin||near&&(!summaryPending||Now-summaryFirstDeferred<280)){
            if(!summaryPending)summaryFirstDeferred=Now;
            summaryPending=true;SyncLight();return;
        }
        Draw();
    }
    void Tick()
    {
        EndTimedQuiet(DateTimeOffset.Now);
        FinishLightPreview();
        if(!test&&Now>=checkScreensAt){checkScreensAt=Now+3000;PruneWindowChoices();SyncDisplays(false);}
        if(!test){
            CheckBreaks();
            if(CanFallback&&Now>=nextHookCheck)ScanWeChat();
            if(logic.HasChats){CheckForegroundChat(GetForegroundWindow());SyncMessagePause();}
        }
        RefreshGreeting(DateTime.Now);
        if(timer.Elapsed(DateTimeOffset.Now)){
            PersistTimer();
            Each(n=>{if(n.opened&&n.view==View.Tools)n.Draw();});
            Notify("倒计时结束","",3);
        }
        Each(n=>{
            if(!test)n.PollDesktop();else _=n.Detect();
            if(n.summaryPending)n.RefreshSummary();
            if(n.checkAt>0&&Now>=n.checkAt+CheckmarkMs)n.SyncCheckmark(n.CurrentLight());
            if(n.timeText!=null)n.SetNumber(n.timeText,"timer",timer.Display(DateTimeOffset.Now));
            if(n.opened&&n.view==View.Messages)n.RefreshMessageStatus();
            n.UpdateClocks(DateTimeOffset.Now);
            n.UpdateQuietLabels();
            n.UpdateProgress();
            n.TickHourlyView();
        });
        if(prefs.Place!=null&&DateTimeOffset.Now>=nextRefresh&&!weatherBusy)_=RefreshWeather();
        if(prefs.Cached!=null&&Current==null){prefs.Cached=null;Save();WeatherChanged();}
    }
    void UpdateProgress()
    {
        if(progressFill==null||media==null||media.Duration.TotalSeconds<=0)return;
        double seconds=Math.Clamp(media.Position.TotalSeconds+(media.Playing?Math.Max(0,Now-mediaAt)*media.Speed/1000d:0),0,media.Duration.TotalSeconds);
        if(scrubbing&&!seekAway)seconds=scrubFraction*media.Duration.TotalSeconds;
        PositionRail(seconds,media.Duration.TotalSeconds,media.Playing,media.Speed);
        if(positionText!=null){
            var value=Format(TimeSpan.FromSeconds(seconds));
            if(value!=positionText.Text)positionText.Text=value;
        }
    }
    static string Format(TimeSpan t)=>$"{(int)t.TotalMinutes}:{t.Seconds:00}";
    void Notify(string title,string body,int channel)
    {
        if(leader!=this){leader.Notify(title,body,channel);return;}
        if(logic.Quiet||closing||(!test&&channel==0&&!prefs.MessagesEnabled))return;
        logic.Notify(title,body,channel,Now);
        ShowNotices();
    }
    void Schedule()
    {
        expiry.Stop();
        if(fallbackNotice!=null&&!logic.Messages.Contains(fallbackNotice))fallbackNotice=null;
        if(test&&!runAlertClock)return;
        if(!logic.Alerts&&logic.CompletionUntil==0)return;
        var earliest=logic.NextExpiry();
        if(earliest==long.MaxValue)return;
        expiry.Interval=TimeSpan.FromMilliseconds(Math.Max(10,earliest-Now));expiry.Start();
    }
    bool SummaryVisible=>peek&&hoverView==HoverView.Overview||(opened&&view is View.Home or View.Player);
    string TaskLabel=>agent.Titles.Length>0?agent.Titles[0]:(!agent.Connected?"任务状态暂不可用":agent.Status=="暂无任务"?"暂无 Codex 任务":agent.Status);
    string Quota=>string.IsNullOrWhiteSpace(agent.Quota)||agent.Quota=="--"?"额度暂不可用":agent.Quota;
    // One primary face across summaries, hover and panel. Even half
    // a DIP changes the advances of the digits and the percent sign.
    TextBlock QuotaText(string? week=null){
        var label=week??Quota;
        var ink=QuotaInk(label,week!=null);
        var text=Text(label,week!=null?12.5:13,ink,true,156);
        text.HorizontalAlignment=HorizontalAlignment.Right;
        DetailTip(text,QuotaTip);
        return text;
    }
    FrameworkElement OverviewQuota(){
        var primary=QuotaPeriod(null,agent.QuotaReset);
        if(agent.WeekQuota is not {Length:>0} week)return primary;
        var block=Stack(primary,Space(0,5),QuotaPeriod(week,agent.WeekReset));
        block.VerticalAlignment=VerticalAlignment.Center;
        return block;
    }
    string WeatherLabel=>Current==null?(prefs.Place==null?"设置天气":leader.weatherBusy?"正在更新":"天气暂不可用"):Current.Name;
    // Pick by local hour, never by redraw. Both screens read the primary's
    // selection even when they enter compact mode at different times.
    static readonly string[][] Greetings=[
        ["夜深了，还好吗？","愿你有个好梦","你还好吗？","愿你一夜好眠","晚安呀"],
        ["早呀，睡得好吗？","早上好呀","早餐吃了吗？","你好吗？","今天有期待吗？","早呀，心情好吗？"],
        ["午饭吃了吗？","中午好呀","上午还顺利吗？","中午歇会儿吗？"],
        ["下午好呀","今天开心吗？","你好吗？","今天顺利吗？","来杯茶吗？"],
        ["你还好吗？","晚上好呀","晚饭吃了吗？","今天过得好吗？","忙完了吗？","今天开心吗？"],
        ["晚安，好梦","今晚还好吗？","愿你做个好梦","今晚过得好吗？"]
    ];
    static string GreetingAt(DateTime local){
        int hour=local.Hour;
        var options=Greetings[hour switch {<5=>0,<11=>1,<14=>2,<18=>3,<23=>4,_=>5}];
        return options[(DateOnly.FromDateTime(local).DayNumber+hour)%options.Length];
    }
    string greeting=GreetingAt(DateTime.Now);
    bool ShowGreeting=>mode==Mode.Weather||mode==Mode.Codex&&agent.Connected&&agent.Titles.Length==0&&agent.Status=="暂无任务";
    void RefreshGreeting(DateTime local){
        var next=GreetingAt(local);
        if(next==greeting)return;
        greeting=next;
        Each(n=>{if(n.shape==Shape.Compact&&n.ShowGreeting)n.Draw();});
    }
    static FrameworkElement CompactDivider()=>MarginOf(new Border{Width=1,Background=Line,Height=16},11,0,11);
    double CompactExtras=>(logic.Quiet?30:logic.Pending.Count switch { 2=>58,1=>32,_=>0 })+(shelf.Files.Count>0?57:0);
    TextBlock? musicQuotaText;
    Image? musicLogo;
    bool ShowMusicQuota=>prefs.MusicQuota&&agent.Running&&agent.Connected&&Quota.EndsWith('%');
    StackPanel MusicSummary(){
        // Reserve the two shortcuts, wave and quota before allocating the song.
        // With no trustworthy quota source, keep the original music-only layout.
        var tail=Row(Space(CompactExtras>80?7:12),SongPart(Part.Wave,Wave()));
        if(ShowMusicQuota){
            var logo=ChatGptIcon();
            musicLogo=(Image)logo.Content;
            musicQuotaText=QuotaText();
            tail.Children.Add(CompactExtras>80?MarginOf(new Border{Width=1,Height=16,Background=Line},6,0,6):CompactDivider());
            tail.Children.Add(logo);
            tail.Children.Add(Space(6));tail.Children.Add(Number(musicQuotaText,"quota"));
        }
        var summary=Split(SongPart(Part.Title,Text(media!.Title,13.5,White,true,180)),tail);
        summary.MaxWidth=BodyLimit-2*Shoulder-32-34-CompactExtras-7;
        // Reserve a consistent title lane so the quota and shortcuts don't
        // move between a short title and a long one.
        if(ShowMusicQuota)summary.Width=Math.Min(278,summary.MaxWidth);
        return Row(Cover(media,23),Space(11),summary);
    }
    void UpdateMusicQuota(){
        if(ShowMusicQuota!=(musicQuotaText!=null)){Draw();return;}
        // A new percentage must not reset the wave, interrupt a click or
        // change the lifetime of the music session. Only remeasure on text changes.
        if(musicLogo!=null&&agent.Working&&breathingLogo==null)BindBreathing(musicLogo);
        if(musicQuotaText!=null&&musicQuotaText.Text!=Quota){
            SetNumber(musicQuotaText,"quota",Quota);
            musicQuotaText.Foreground=QuotaInk(Quota,false);
            var panel=page.Child!;
            panel.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            Resize(Math.Max(panel.DesiredSize.Width,124),panel.DesiredSize.Height+content.Margin.Top+content.Margin.Bottom,true);
        }else SyncLight();
    }
    FrameworkElement Compact()
    {
        StackPanel row;
        if(mode==Mode.Music)
            row=MusicSummary();
        else if(mode==Mode.Codex){
            var task=ShowGreeting?leader.greeting:(agent.NeedsInput?"等你操作 · ":"")+TaskLabel+(agent.Titles.Length>1?$"  +{agent.Titles.Length-1}":"");
            // Give the selected period its natural width. Only the task title
            // may ellipsize, even with two unread app buttons beside the quota.
            FrameworkElement taskLabel=SharedPart(Part.Headline,RefreshInk(Text(task,13,White,true,170),"task"));
            if(agent.Working&&agent.Activities.FirstOrDefault()?.Started is {} start){
                var clock=ClockLabel(now=>DurationLabel(start,now,true),11.5,Grey,true);
                clock.MinWidth=(DateTimeOffset.Now-start).TotalHours>=1?55:33;
                clock.TextAlignment=TextAlignment.Right;
                taskLabel=Split(taskLabel,MarginOf(clock,6));
                taskLabel.MaxWidth=170;
            }
            var summary=Split(taskLabel,Row(CompactDivider(),SharedPart(Part.Allowance,Number(QuotaText(),"quota"))));
            summary.MaxWidth=BodyLimit-2*Shoulder-32-25-CompactExtras-6;
            row=Row(SharedPart(Part.Badge,ChatGptIcon()),Space(9),summary);
        }else{
            row=Row(RefreshInk(Text(leader.greeting,13,White,true),"greeting"),CompactDivider(),
                SharedPart(Part.Sky,WeatherArt(Current,23)),Space(9),SharedPart(Part.Conditions,RefreshInk(Text(WeatherLabel,13.5,White,true),"sky")));
            if(Current is {} w){row.Children.Add(Space(9));row.Children.Add(SharedPart(Part.Degrees,Temperature(w,14)));}
        }
        if(shelf.Files.Count>0)row.Children.Add(MarginOf(ShelfShortcut,8));
        if(logic.Quiet)row.Children.Add(MarginOf(Icon("\uE708",12,Grey),10));
        else if(logic.Pending.Count>0)row.Children.Add(MarginOf(PendingApps(),8));
        return Center(MarginOf(row,16,6,16,9));
    }
    FrameworkElement CodexSummary()
    {
        var sub=agent.Titles.Length>0?$"Codex  ·  {agent.Titles.Length} 项  ·  {agent.Status}":"Codex";
        var title=RefreshInk(Text(TaskLabel,14,White,true),"task");
        if(opened)title.ToolTip=TaskLabel;
        var lines=Stack(SharedPart(Part.Headline,title),Space(0,3),TaskCaption(sub));
        lines.VerticalAlignment=VerticalAlignment.Center;
        var left=Split(MarginOf(lines,0,0,10),OverviewQuota());
        var status=Split(MarginOf(SharedPart(Part.Badge,ChatGptIcon()),0,0,10),left,fitStart:true);
        return mode==Mode.Music?SharedPart(Part.Codex,status):status;
    }
    FrameworkElement NoticeList()
    {
        var p=Stack();p.Width=opened?FullWidth:330;
        foreach(var card in logic.OrderedCards()){
            if(p.Children.Count>0)p.Children.Add(Divider());
            if(card.Chat is {} msg){p.Children.Add(MessageCard(msg,p.Width));continue;}
            if(card.Light==LightKind.Wellness){p.Children.Add(BreakNotice());continue;}
            var s=card.Info!;
            if(ReferenceEquals(s,logic.TaskDone)){
                FrameworkElement badge=card.Light==LightKind.Completed?CompletionBadge():Icon(s.Title==TipTitle?"\uE8F2":"\uE73E",16,Mint);
                p.Children.Add(Row(badge,Space(9),Text(s.Title+(s.Count>1?$" ×{s.Count}":""),13,Mint,true),Space(10),Text(s.Body,13,White,false,p.Width-153)));
            }else if(card.Light==LightKind.Timer){
                p.Children.Add(Row(Icon("\uE916",17,Coral),Space(10),Text("倒计时结束",13,Coral,true)));
            }else if(card.Light==LightKind.Waiting){
                var hint=Row(Icon("\uE8BD",16,Amber),Space(10),Text(WaitTitle,13,Amber,true),Space(18),Text("打开 ChatGPT  ›",12,White));
                p.Children.Add(Btn(hint,()=>ActivateShortcut(null),null,"打开 ChatGPT 处理请求",p.Width,30));
            }else p.Children.Add(Row(Icon(s.Title.Contains("静音")?"\uE74F":"\uE945",17,Mint),Space(10),Text(s.Title,13,White,true,p.Width-29)));
        }
        return MarginOf(p,20,opened?0:11,20,14);
    }
}
