using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Island;
internal partial class Notch
{
    // Lay out content once per target. During the tween only the mask, offset and opacity change.
    readonly Grid frame=new(){Background=Ink};
    readonly TranslateTransform lift=new();
    readonly UnreadLight glint=new();
    ScaleTransform rimScale=>glint.ContourScale;
    readonly Border rim=new(){
        HorizontalAlignment=HorizontalAlignment.Center,VerticalAlignment=VerticalAlignment.Top,
        IsHitTestVisible=false
    };
    static readonly SolidColorBrush Amber=B("#FFA14C"),Coral=B("#FF7970");
    long previewLightUntil;
    bool PreviewingLight=>leader.previewLightUntil>Now;
    LightKind CurrentLight(){
        if(shape==Shape.Hidden)return LightKind.Off;
        if(!logic.Quiet&&logic.Alerts){
            var light=logic.CurrentCard.Light;
            return light==LightKind.Completed&&logic.CompletionUntil<=Now?LightKind.Off:light;
        }
        if(PreviewingLight)return LightKind.Notification;
        if(logic.Quiet)return LightKind.Off;
        return logic.IdleLight(agent.NeedsInput,agent.Working);
    }
    void SyncLight(bool transition=false){
        RefreshWaitingMarker();
        var kind=CurrentLight();
        SyncCheckmark(kind);
        glint.Configure(kind,shape==Shape.Panel||prefs.Floating,prefs.LightLevel,Animate,Shoulder,transition,
            kind==LightKind.Completed?logic.TaskDone!.Order:0,logic.CompletionIsReply,logic.CompletionUntil);
        if(!agent.Working||shape==Shape.Hidden||logic.Quiet)StopBreathing();
    }
    void PreviewLight(){
        leader.previewLightUntil=Now+6000;
        if(opened)Collapse();
        Each(n=>n.Draw());
    }
    void FinishLightPreview(){
        if(previewLightUntil==0||Now<previewLightUntil)return;
        previewLightUntil=0;
        Each(n=>n.Draw());
    }
    readonly record struct Outline(double Width,double Height,double Round,double Visible);
    Outline start,end,currentOutline;
    int motionId;
    static readonly DependencyProperty PhaseProperty=DependencyProperty.Register(
        "Phase",typeof(double),typeof(Notch),new PropertyMetadata(1d,(d,e)=>((Notch)d).PaintOutline((double)e.NewValue)));
    void SetupMotion(){
        Content=surface;surface.Children.Add(Glass);surface.Children.Add(edgeBridge);
        surface.Children.Add(water);water.Request=TogglePrivacy;surface.Children.Add(frame);
        frame.Clip=Geometry.Empty;frame.Children.Add(outgoing);frame.Children.Add(shell);
        page.RenderTransform=pageOffset;
        var depart=new TransformGroup();
        depart.Children.Add(exitOffset);depart.Children.Add(lift);
        outgoing.RenderTransform=depart;
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(outgoing,System.Windows.Input.KeyboardNavigationMode.None);
        shell.RenderTransform=lift;
        // Keep the rim on the moving edge while the content is laid out only once.
        rim.RenderTransform=lift;rim.Child=glint;
        frame.Children.Add(glimmer);
        frame.Children.Add(rim);
    }
    void PaintOutline(double f)
    {
        sampledPhase=f;
        var value=currentOutline=SampleOutline(f);
        double h=value.Height,u=value.Round;
        double y=CapsuleGap*u;
        double mid=(frame.ActualWidth>0?frame.ActualWidth:Width)/2;
        water.Follow(mid+value.Width*.5-Shoulder,y,h,value.Visible);
        lift.Y=y;
        if(songLinks.Count>0)MoveSong(f);
        frame.Opacity=value.Visible;
        if(end.Height>0&&glint.Kind!=LightKind.Off){
            double sx=(value.Width-2*Shoulder)/(end.Width-2*Shoulder);
            double sy=h/end.Height;
            rimScale.ScaleX=sx;rimScale.ScaleY=sy;
            // Keep a subtle line while the old and new curvatures differ most.
            double fit=Math.Min(Math.Min(sx,sy),1/Math.Max(1,Math.Max(sx,sy)));
            rim.Opacity=.18+.82*Ease((fit-.25)/.69);
        }else {rimScale.ScaleX=rimScale.ScaleY=1;rim.Opacity=1;}
        if(h<.5||value.Visible<.003){frame.Clip=Geometry.Empty;StyleCapsule(Geometry.Empty,0,0,0);return;}
        double left=mid-value.Width/2+Shoulder,right=2*mid-left;
        double bottom=y+h,r=Math.Min(h*.5,25),t=Math.Min(h*.39,Shoulder);
        // Opposite tangents at the top make the two silhouettes meet smoothly.
        double dx=r*u-t*(1-u),dy=r*u+t*(1-u);
        var g=new StreamGeometry();
        using(var c=g.Open()){
            c.BeginFigure(new(left+dx,y),true,true);
            c.LineTo(new(right-dx,y),true,false);
            c.QuadraticBezierTo(new(right,y),new(right,y+dy),true,false);
            c.LineTo(new(right,bottom-r),true,false);
            c.QuadraticBezierTo(new(right,bottom),new(right-r,bottom),true,false);
            c.LineTo(new(left+r,bottom),true,false);
            c.QuadraticBezierTo(new(left,bottom),new(left,bottom-r),true,false);
            c.LineTo(new(left,y+dy),true,false);
            c.QuadraticBezierTo(new(left,y),new(left+dx,y),true,false);
        }
        g.Freeze();frame.Clip=g;StyleCapsule(g,u,value.Visible,h);
    }
    void Resize(double width,double height,bool motion){
        bool hidden=shape==Shape.Hidden;
        bool capsule=shape==Shape.Panel||prefs.Floating;
        double w=hidden?92:Math.Ceiling(width)+2*Shoulder;
        double h=hidden?0:Math.Ceiling(height);
        var next=new Outline(w,h,capsule?1:0,hidden?0:1);
        UpdateEdge(w);
        SyncPrivacy(motion);
        SyncLight(motion&&end!=next&&glint.Kind!=CurrentLight());
        if(next==end&&motion)return;
        var from=currentOutline;
        bool run=motion&&Animate&&from.Width>0&&from!=next;
        double vx=horizontal.Speed(sampledPhase),vy=vertical.Speed(sampledPhase);
        int id=++motionId;
        // Retarget the live clock in one operation. Removing it first
        // would briefly paint its *old* destination on a rapid reversal.
        start=from;end=next;
        frame.IsHitTestVisible=!hidden;
        if(!hidden){
            frame.Visibility=Visibility.Visible;
            shell.Width=rim.Width=w;shell.Height=rim.Height=h;
        }
        content.BeginAnimation(OpacityProperty,null);
        if(!run){
            BeginAnimation(PhaseProperty,null);
            PaintOutline(1);frame.Visibility=hidden?Visibility.Collapsed:Visibility.Visible;
            if(hidden)page.Child=null;
            return;
        }
        PlanMotion(from,next,vx,vy);
        var phase=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(motionMs)){
            FillBehavior=FillBehavior.Stop};
        phase.Completed+=(_,_)=>{
            if(id!=motionId||closing)return;
            start=end;
            BeginAnimation(PhaseProperty,null);
            if(sampledPhase!=1)PaintOutline(1);
            if(hidden){frame.Visibility=Visibility.Collapsed;page.Child=null;}
        };
        BeginAnimation(PhaseProperty,phase,HandoffBehavior.SnapshotAndReplace);
        PaintOutline(0);
        if(!hidden&&outgoing.Child==null&&from.Visible<.99)
            content.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(145)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop});
    }
    readonly DispatcherTimer desktopRefresh=new(){Interval=TimeSpan.FromMilliseconds(32)};
    nint foregroundHook,locationHook,minimizeHook;
    WinEvent? desktopCallback;
    void StartDesktopEvents(){
        desktopRefresh.Tick+=(_,_)=>{desktopRefresh.Stop();Each(n=>n.PollDesktop());};
        desktopCallback=(_,evt,win,obj,child,_,_)=>{
            if(closing||win==0||obj!=0||child!=0||Own(win))return;
            if(evt==0x800B&&win!=GetForegroundWindow())return;
            if(evt==3)CheckForegroundChat(win);
            if(!desktopRefresh.IsEnabled)desktopRefresh.Start();
        };
        // Out-of-context events for the active window. A slow polling fallback remains.
        foregroundHook=SetWinEventHook(3,3,0,desktopCallback,0,0,2);
        minimizeHook=SetWinEventHook(0x16,0x17,0,desktopCallback,0,0,2);
        locationHook=SetWinEventHook(0x800B,0x800B,0,desktopCallback,0,0,2);
    }
    void StopDesktopEvents(){
        desktopRefresh.Stop();
        foreach(var id in new[]{foregroundHook,locationHook,minimizeHook})if(id!=0)UnhookWinEvent(id);
    }
}
