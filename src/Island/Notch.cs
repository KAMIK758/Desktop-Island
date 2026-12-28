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
    const double Shoulder=11;
    long mediaAt=Now;
    TextBlock? timeText,positionText;
    Border? progressFill;
    int clipboardRequest;
    string[] clipboard=[];
    string clipStatus="";
    public Notch(bool testing,bool checkHost=false) : this(testing,checkHost,null,null) {}
    Notch(bool testing,bool checkHost,Notch? parent,System.Windows.Forms.Screen? target)
    {
        test=testing;hostCheck=checkHost;leader=parent??this;display=target;
        if(parent!=null){
            prefs=parent.prefs;bridge=parent.bridge;weather=parent.weather;codex=parent.codex;
            logic=parent.logic;timer=parent.timer;shelf=parent.shelf;
            agent=parent.agent;media=parent.media;mediaAt=parent.mediaAt;
            screenCheck=parent.screenCheck;
        }else{
            weather=new();bridge=new();codex=new();logic=new();timer=new();shelf=new();
            prefs=test?new():Preferences.Load();logic.Quiet=prefs.Dnd;breaks.Step(prefs,Now,0);
            members.Add(this);
        }
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("Theme.xaml",UriKind.Relative)});
        Title="灵动岛";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        Width=470;Height=576;Top=0;Left=(SystemParameters.PrimaryScreenWidth-Width)/2;
        ShowInTaskbar=false;ShowActivated=false;AllowsTransparency=true;
        Background=Brushes.Transparent;Topmost=!test;FontFamily=new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI");FontSize=13;Foreground=White;
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        SetupMotion();
        shell.Children.Add(content);content.Children.Add(page);content.Children.Add(notices);
        content.HorizontalAlignment=HorizontalAlignment.Center;content.VerticalAlignment=VerticalAlignment.Top;
        frame.SizeChanged+=(_,_)=>PaintOutline((double)GetValue(PhaseProperty));
        shell.MouseEnter+=(_,_)=>{leave.Stop();leader.SyncMessagePause();if(!opened&&!peek&&!test)hover.Start();};
        shell.MouseLeave+=(_,_)=>{hover.Stop();leader.SyncMessagePause();if(!opened&&peek&&!test)leave.Start();};
        leave.Tick+=(_,_)=>{leave.Stop();if(!shell.IsMouseOver&&!opened){peek=false;Draw();}};
        hover.Tick+=(_,_)=>{hover.Stop();if(!opened && shell.IsMouseOver){peek=true;Draw();}};
        shell.PreviewMouseLeftButtonDown+=(_,_)=>{
            // A file hover opens a drop target without taking focus. A later click
            // must still opt into keyboard focus before opening Win+V or a text box.
            if(!test&&opened&&!modal&&!dragging&&GetForegroundWindow()!=handle)FocusIsland();
        };
        shell.MouseLeftButtonDown+=(_,e)=>{if(!opened){Open(logic.TaskDone?.Title==TipTitle?View.Messages:View.Home);e.Handled=true;}};
        shell.MouseRightButtonDown+=(_,e)=>{if(!opened){Open(View.Settings);e.Handled=true;}};
        PreviewKeyDown+=(_,e)=>{if(e.Key==Key.Escape){Collapse();e.Handled=true;}};
        Deactivated+=(_,_)=>{if(!test&&!dragging&&!modal&&opened)Collapse();};
        shell.AllowDrop=true;
        shell.PreviewDragEnter+=FileOver;shell.PreviewDragOver+=FileOver;shell.PreviewDrop+=FileDrop;
        shell.DragLeave+=(_,_)=>{if(dragOpen&&!dragging)Ui(()=>{if(dragOpen&&!OnIsland(Mouse.GetPosition(this)))Collapse();});};
        tick.Tick+=(_,_)=>Tick();
        expiry.Tick+=(_,_)=>{expiry.Stop();SyncMessagePause();if(logic.Expire(Now))Each(n=>n.Draw(true,true));Schedule();};
        SourceInitialized+=(_,_)=>StartHost();
        Closed+=(_,_)=>{leave.Stop();StopHost();};
    }
    void Draw(bool motion=true,bool alertsOnly=false)
    {
        if(closing)return;
        var prev=shape;
        shape=logic.Select(desktop==Desktop.Slim&&(!prefs.MaxSlim||PreviewingLight)?Desktop.Normal:desktop,opened,peek);
        shell.Cursor=opened?Cursors.Arrow:Cursors.Hand;
        bool reuse=alertsOnly&&prev==Shape.Panel&&shape==Shape.Panel&&pendingMask==PendingMask;
        pendingMask=PendingMask;
        if(shape==Shape.Hidden){
            // Keep the existing compact content while it recedes, without retaining alerts.
            notices.Child=null;
            if(prev is not (Shape.Hidden or Shape.Compact or Shape.Peek))page.Child=null;
            Resize(70,5,motion);return;
        }
        if(!reuse){
            progressFill=null;positionText=null;timeText=null;taskRows=null;taskDetails=null;
            page.Child=shape switch {
                Shape.Panel=>Panel(),Shape.Peek=>Preview(),Shape.Compact=>Compact(),_=>null
            };
        }
        if(shape==Shape.Bar){
            notices.Child=null;
            Resize(70,5,motion);return;
        }
        // Keep a message under the pointer while the preview opens beneath it.
        bool above=shape==Shape.Peek&&logic.Message!=null;
        if(above!=(content.Children[0]==notices)){
            content.Children.Remove(notices);content.Children.Insert(above?0:1,notices);
        }
        var free=new Size(double.PositiveInfinity,double.PositiveInfinity);
        bool show=logic.Alerts&&!logic.Quiet&&shape is Shape.Alerts or Shape.Panel or Shape.Peek;
        var crowded=show&&logic.Message!=null;
        if(taskRows!=null)taskRows.MaxHeight=crowded?78:126;
        if(taskDetails!=null)taskDetails.MaxHeight=crowded?57:76;
        page.Child?.Measure(free);
        var main=page.Child?.DesiredSize??default;
        notices.Child=show?Scroll(NoticeList(),Math.Max(60,Height-20-main.Height)):null;
        notices.Child?.Measure(free);
        var extra=notices.Child?.DesiredSize??default;
        var size=new Size(Math.Max(main.Width,extra.Width),main.Height+extra.Height);
        Resize(Math.Max(size.Width,shape==Shape.Compact?124:0),size.Height,motion);
    }
    void Open(View which)
    {
        if(closing)return;
        Each(n=>{if(n!=this&&n.opened&&!n.modal&&!n.dragging)n.CollapseCore(false);});
        opened=true;peek=false;hover.Stop();leave.Stop();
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
        if(view==View.Clipboard){clipStatus="正在读取 Windows 剪贴板…";_=ReadClipboard();}
        Draw();
    }
    void Collapse()=>CollapseCore(true);
    void CollapseCore(bool restore)
    {
        opened=false;dragOpen=false;peek=false;hover.Stop();leave.Stop();
        ResetClipboard();
        if(!test){
            SetStyle(handle,-20,GetStyle(handle,-20)|0x08000000);
            if(restore&&GetForegroundWindow()==handle&&previous!=0&&!IsIconic(previous)&&!MouseDownAnywhere())SetForegroundWindow(previous);
            previous=0;desktop=Detect();
        }
        Draw();
    }
    void Music(MediaInfo? m)
    {
        var old=media;media=m;mediaAt=Now;
        if(m!=null&&old!=null&&old.Title==m.Title&&old.Artist==m.Artist&&old.Duration==m.Duration&&old.Playing==m.Playing&&old.CanToggle==m.CanToggle&&old.CanNext==m.CanNext&&old.CanPrevious==m.CanPrevious&&old.Cover==m.Cover){UpdateProgress();return;}
        if(!opened||view is View.Home or View.Player or View.Tools)Draw();
    }
    void Agent(CodexState s)
    {
        agent=s;
        if(SummaryVisible||(!opened&&mode!=Mode.Music))Draw();
    }
    void Tick()
    {
        FinishLightPreview();
        if(!test&&Now>=checkScreensAt){checkScreensAt=Now+3000;SyncDisplays(false);}
        if(!test){
            CheckBreaks();
            if(CanFallback&&Now>=nextHookCheck)ScanWeChat();
            if(logic.HasChats){CheckForegroundChat(GetForegroundWindow());SyncMessagePause();}
        }
        if(timer.Elapsed(DateTimeOffset.Now)){
            Each(n=>{if(n.opened&&n.view==View.Tools)n.Draw();});
            Notify("倒计时结束","",2);
        }
        Each(n=>{
            if(!test)n.PollDesktop();else _=n.Detect();
            if(n.timeText!=null)n.timeText.Text=timer.Display(DateTimeOffset.Now);
            if(n.opened&&n.view==View.Messages)n.RefreshMessageStatus();
            n.UpdateProgress();
        });
        if(prefs.Place!=null&&DateTimeOffset.Now>=nextRefresh&&!weatherBusy)_=RefreshWeather();
        if(prefs.Cached!=null&&Current==null){prefs.Cached=null;Save();WeatherChanged();}
    }
    void UpdateProgress()
    {
        if(progressFill==null||media==null||media.Duration.TotalSeconds<=0)return;
        double seconds=Math.Clamp(media.Position.TotalSeconds+(media.Playing?(Now-mediaAt)/1000d:0),0,media.Duration.TotalSeconds);
        progressFill.Width=FullWidth*seconds/media.Duration.TotalSeconds;
        if(positionText!=null)positionText.Text=Format(TimeSpan.FromSeconds(seconds));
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
        if(!logic.Alerts||test&&!runAlertClock)return;
        var earliest=logic.NextExpiry();
        if(earliest==long.MaxValue)return;
        expiry.Interval=TimeSpan.FromMilliseconds(Math.Max(10,earliest-Now));expiry.Start();
    }
    bool SummaryVisible=>peek||(opened&&view is View.Home or View.Player);
    string TaskLabel=>agent.Titles.Length>0?agent.Titles[0]:(!agent.Connected?"任务状态暂不可用":agent.Status=="暂无任务"?"暂无 Codex 任务":agent.Status);
    string Quota=>string.IsNullOrWhiteSpace(agent.Quota)||agent.Quota=="--"?"额度暂不可用":agent.Quota;
    string WeatherLabel=>Current==null?(prefs.Place==null?"设置天气":leader.weatherBusy?"正在更新":"天气暂不可用"):Current.Name;
    FrameworkElement Compact()
    {
        StackPanel row;
        if(mode==Mode.Music)
            row=Row(Cover(media,23),Space(11),Text(media!.Title,13.5,White,true,180),Space(14),Wave());
        else if(mode==Mode.Codex){
            var task=TaskLabel+(agent.Titles.Length>1?$"  +{agent.Titles.Length-1}":"");
            row=Row(Busy(agent.Status=="正在执行"),Space(9),Text(task,13,White,true,logic.Pending.Count>1?142:170),
              MarginOf(new Border{Width=1,Background=Line,Height=16},11,0,11),Text(Quota,12.5,Mint,true,156));
        }else{
            row=Row(WeatherArt(Current,23),Space(9),Text(WeatherLabel,13.5,White,true));
            if(Current is {} w){row.Children.Add(Space(9));row.Children.Add(Text(w.Temp,14,Gold,true));}
        }
        if(logic.Quiet)row.Children.Add(MarginOf(Icon("\uE708",12,Grey),10));
        else if(logic.Pending.Count>0)row.Children.Add(MarginOf(PendingApps(),8));
        return Center(MarginOf(row,16,6,16,9));
    }
    FrameworkElement Preview()
    {
        if(mode==Mode.Weather){
            var weather=Split(Row(WeatherArt(Current,35),Space(12),Stack(Text(WeatherLabel,14,White,true),
                Space(0,3),Text(prefs.Place?.Label??"点击选择城市",12,Grey,false,176))),Text(Current?.Temp??"",18,Gold,true));
            var block=Stack(weather);
            block.Width=286;
            AddPending(block);
            return MarginOf(block,20,11,20,15);
        }
        var p=Stack();p.Width=FullWidth;
        if(mode==Mode.Music){
            var artist=string.IsNullOrWhiteSpace(media!.Artist)?"正在播放":media.Artist;
            p.Children.Add(Split(Row(Cover(media,38),Space(12),Stack(Text(media.Title,14,White,true,252),
                Space(0,3),Text(artist,12,Grey,false,252))),Wave()));
            p.Children.Add(Divider());
        }
        if(agent.Running){p.Children.Add(CodexSummary());p.Children.Add(Divider());}
        p.Children.Add(WeatherSummary(false));AddPending(p);
        return MarginOf(p,20,11,20,14);
    }
    FrameworkElement CodexSummary()
    {
        var sub=agent.Titles.Length>0?$"Codex  ·  {agent.Titles.Length} 项  ·  {agent.Status}":"Codex";
        var title=Text(TaskLabel,14,White,true);
        if(opened)title.ToolTip=TaskLabel;
        var lines=Stack(title,Space(0,3),Text(sub,12,Grey));
        var left=Split(MarginOf(lines,0,0,10),Text(Quota,13,Mint,true,148));
        return Split(MarginOf(Busy(agent.Status=="正在执行"),0,0,10),left,fitStart:true);
    }
    FrameworkElement NoticeList()
    {
        var p=Stack();p.Width=opened?FullWidth:330;
        void LineBreak(){if(p.Children.Count>0)p.Children.Add(Divider());}
        foreach(var msg in logic.Messages){LineBreak();p.Children.Add(MessageCard(msg,p.Width));}
        if(logic.Reminder!=BreakType.None){LineBreak();p.Children.Add(BreakNotice());}
        if(logic.TaskDone is {} t){
            LineBreak();
            bool reply=t.Title.EndsWith("已回复")||t.Title==TipTitle;
            p.Children.Add(Row(Icon(reply?"\uE8F2":"\uE73E",16,Mint),Space(9),Text(t.Title+(t.Count>1?$" ×{t.Count}":""),13,Mint,true),Space(10),Text(t.Body,13,White,false,p.Width-153)));
        }
        if(logic.Status is {} s){
            LineBreak();
            p.Children.Add(Row(Icon(s.Title.Contains("静音")?"\uE74F":"\uE945",17,Mint),Space(10),Text(s.Title,13,White,true,p.Width-29)));
        }
        return MarginOf(p,20,opened?0:11,20,14);
    }
}
