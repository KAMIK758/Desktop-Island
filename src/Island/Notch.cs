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
    readonly Grid shell=new(){Background=Ink,HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,ClipToBounds=true};
    readonly StackPanel content=Stack();
    readonly Border notices=new();
    readonly Border page=new();
    readonly DispatcherTimer leave=new(){Interval=TimeSpan.FromMilliseconds(150)};
    Shape shape;
    Desktop desktop;
    bool peek,opened,dragging;
    View view;
    MediaInfo? media;
    ImageSource? messageIcon;
    CodexState agent=new(false,"额度暂不可用","","正在连接",[],false);
    Mode mode=>prefs.PinWeather?Mode.Weather:Logic.Choose(media?.Playing==true,agent.Running);
    static bool Animate=>SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
    const double FullWidth=352;
    const double Shoulder=11;
    long mediaAt=Now;
    double lastW,lastH;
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
            agent=parent.agent;media=parent.media;mediaAt=parent.mediaAt;messageIcon=parent.messageIcon;
            screenCheck=parent.screenCheck;
        }else{
            weather=new();bridge=new();codex=new();logic=new();timer=new();shelf=new();
            prefs=test?new():Preferences.Load();logic.Quiet=prefs.Dnd;
            members.Add(this);
        }
        Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("Theme.xaml",UriKind.Relative)});
        Title="灵动岛";WindowStyle=WindowStyle.None;ResizeMode=ResizeMode.NoResize;
        Width=470;Height=576;Top=0;Left=(SystemParameters.PrimaryScreenWidth-Width)/2;
        ShowInTaskbar=false;ShowActivated=false;AllowsTransparency=true;
        Background=Brushes.Transparent;Topmost=!test;FontFamily=new FontFamily("Segoe UI Variable Text, Microsoft YaHei UI");FontSize=13;Foreground=White;
        UseLayoutRounding=true;TextOptions.SetTextFormattingMode(this,TextFormattingMode.Display);
        var root=new Grid();Content=root;root.Children.Add(shell);
        shell.Children.Add(content);content.Children.Add(page);content.Children.Add(notices);
        content.HorizontalAlignment=HorizontalAlignment.Center;content.VerticalAlignment=VerticalAlignment.Top;
        shell.SizeChanged+=(_,_)=>ClipNotch();
        shell.MouseEnter+=(_,_)=>{leave.Stop();if(!opened&&!peek&&!test)hover.Start();};
        shell.MouseLeave+=(_,_)=>{hover.Stop();if(!opened&&peek&&!test)leave.Start();};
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
        expiry.Tick+=(_,_)=>{expiry.Stop();if(logic.Expire(Now))Each(n=>n.Draw(true,true));Schedule();};
        SourceInitialized+=(_,_)=>StartHost();
        Closed+=(_,_)=>{leave.Stop();StopHost();};
    }
    void ClipNotch()
    {
        var w=shell.ActualWidth;var h=shell.ActualHeight;
        if(w<3||h<2)return;
        var t=Math.Min(h*.4,Shoulder);
        var r=Math.Min(h*.48,25);
        var g=new StreamGeometry();
        using(var ctx=g.Open()){
            ctx.BeginFigure(new(Shoulder-t,0),true,true);
            ctx.LineTo(new(w-Shoulder+t,0),true,false);
            ctx.QuadraticBezierTo(new(w-Shoulder,0),new(w-Shoulder,t),true,false);
            ctx.LineTo(new(w-Shoulder,h-r),true,false);
            ctx.QuadraticBezierTo(new(w-Shoulder,h),new(w-Shoulder-r,h),true,false);
            ctx.LineTo(new(Shoulder+r,h),true,false);
            ctx.QuadraticBezierTo(new(Shoulder,h),new(Shoulder,h-r),true,false);
            ctx.LineTo(new(Shoulder,t),true,false);
            ctx.QuadraticBezierTo(new(Shoulder,0),new(Shoulder-t,0),true,false);
        }
        g.Freeze();shell.Clip=g;
    }
    void Resize(double width,double height,bool motion)
    {
        width=Math.Ceiling(width)+2*Shoulder;height=Math.Ceiling(height);
        bool change=lastW!=width||lastH!=height;
        bool run=motion&&lastW>0&&Animate&&change;
        var ms=height>lastH?240:180;
        void Size(DependencyProperty prop,double target){
            var from=(double)shell.GetValue(prop);
            shell.BeginAnimation(prop,null);shell.SetValue(prop,target);
            if(run&&!double.IsNaN(from)&&Math.Abs(from-target)>0.5)
                shell.BeginAnimation(prop,new DoubleAnimation(from,target,TimeSpan.FromMilliseconds(ms)){EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
        }
        if(change||!motion){Size(WidthProperty,width);Size(HeightProperty,height);}
        if(run)content.BeginAnimation(OpacityProperty,new DoubleAnimation(.35,1,TimeSpan.FromMilliseconds(ms*.7)){FillBehavior=FillBehavior.Stop});
        lastW=width;lastH=height;
    }
    void Draw(bool motion=true,bool alertsOnly=false)
    {
        if(closing)return;
        var prev=shape;
        shape=logic.Select(desktop==Desktop.Slim&&!prefs.MaxSlim?Desktop.Normal:desktop,opened,peek);
        shell.Visibility=shape==Shape.Hidden?Visibility.Collapsed:Visibility.Visible;
        shell.Cursor=opened?Cursors.Arrow:Cursors.Hand;
        bool reuse=alertsOnly && prev==Shape.Panel && shape==Shape.Panel;
        if(!reuse){
            progressFill=null;positionText=null;timeText=null;taskRows=null;taskDetails=null;
            page.Child=shape switch {
                Shape.Panel=>Panel(),Shape.Peek=>Preview(),Shape.Compact=>Compact(),_=>null
            };
        }
        notices.Child=logic.Alerts&&!logic.Quiet && shape is Shape.Alerts or Shape.Panel or Shape.Peek?NoticeList():null;
        if(shape==Shape.Hidden){lastW=lastH=0;return;}
        if(shape==Shape.Bar){Resize(70,5,motion);return;}
        var free=new Size(double.PositiveInfinity,double.PositiveInfinity);
        notices.Child?.Measure(free);
        // Reserve room for simultaneous notifications without hiding the weather row or resetting the task list.
        var crowded=notices.Child?.DesiredSize.Height>94;
        if(taskRows!=null)taskRows.MaxHeight=crowded?78:126;
        if(taskDetails!=null)taskDetails.MaxHeight=crowded?57:76;
        page.Child?.Measure(free);
        var main=page.Child?.DesiredSize??default;var extra=notices.Child?.DesiredSize??default;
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
        if(SummaryVisible||(!opened&&!prefs.PinWeather&&mode!=Mode.Music))Draw();
    }
    void Tick()
    {
        if(!test&&Now>=checkScreensAt){checkScreensAt=Now+3000;SyncDisplays(false);}
        if(!test&&CanFallback&&Now>=nextHookCheck)ScanWeChat();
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
        if(!logic.Alerts||test)return;
        var earliest=new[]{logic.Message,logic.Status,logic.TaskDone}.Where(z=>z!=null).Min(z=>z!.Until);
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
            row=Row(Busy(agent.Status=="正在执行"),Space(9),Text(task,13,White,true,170),
              MarginOf(new Border{Width=1,Background=Line,Height=16},11,0,11),Text(Quota,12.5,Mint,true,156));
        }else{
            row=Row(WeatherArt(Current,23),Space(9),Text(WeatherLabel,13.5,White,true));
            if(Current is {} w){row.Children.Add(Space(9));row.Children.Add(Text(w.Temp,14,Gold,true));}
        }
        if(logic.Quiet)row.Children.Add(MarginOf(Icon("\uE708",12,Grey),10));
        return Center(MarginOf(row,16,6,16,9));
    }
    FrameworkElement Preview()
    {
        if(mode==Mode.Weather){
            var weather=Split(Row(WeatherArt(Current,35),Space(12),Stack(Text(WeatherLabel,14,White,true),
                Space(0,3),Text(prefs.Place?.Label??"点击选择城市",12,Grey,false,176))),Text(Current?.Temp??"",18,Gold,true));
            var block=Stack(weather);
            if(agent.Running){block.Children.Add(Divider());block.Children.Add(CodexSummary());}
            block.Width=agent.Running?FullWidth:286;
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
        p.Children.Add(WeatherSummary(false));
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
        var p=Stack();p.Width=opened?FullWidth:308;
        void LineBreak(){if(p.Children.Count>0)p.Children.Add(Divider());}
        if(logic.Message is {} m){
            bool qq=m.Title.StartsWith("QQ",StringComparison.OrdinalIgnoreCase);
            var sender=m.Title.StartsWith("微信 · ")||m.Title.StartsWith("QQ · ")?m.Title[5..]:m.Title;
            var icon=Disc("\uE8BD",White,qq?B("#2189DD"):B("#18AF66"),32);
            if(messageIcon!=null){icon.Child=null;icon.Background=new ImageBrush(messageIcon){Stretch=Stretch.Uniform};icon.CornerRadius=new(7);}
            var title=Split(Text(sender,14,White,true,p.Width-100),Text(m.Count>1?$"{m.Count} 条":qq?"QQ":"微信",11.5,Grey));
            var inner=Stack(title);inner.Width=p.Width-44;
            if(prefs.Body&&m.Body!=""){
                var body=Text(m.Body,13,Grey,false,p.Width-45);body.TextWrapping=TextWrapping.Wrap;body.LineHeight=19;body.MaxHeight=39;
                inner.Children.Add(MarginOf(body,0,3));
            }
            p.Children.Add(Row(icon,Space(12),inner));
        }
        if(logic.TaskDone is {} t){
            LineBreak();
            bool reply=t.Title.EndsWith("已回复")||t.Title==TipTitle;
            p.Children.Add(Row(Icon(reply?"\uE8F2":"\uE73E",16,Mint),Space(9),Text(t.Title+(t.Count>1?$" ×{t.Count}":""),13,Mint,true),Space(10),Text(t.Body,13,White,false,p.Width-153)));
        }
        if(logic.Status is {} s){
            LineBreak();
            p.Children.Add(Row(Icon(s.Title.Contains("静音")?"\uE74F":"\uE945",17,Mint),Space(10),Text(s.Title,13,White,true,p.Width-29)));
        }
        return MarginOf(p,18,opened?0:12,18,14);
    }
}
