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
    readonly TranslateTransform lift=new(),contentLift=new();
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
            kind==LightKind.Completed?logic.TaskDone!.Order:0,logic.CompletionUntil);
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
        "Phase",typeof(double),typeof(Notch),new PropertyMetadata(1d,(d,e)=>((Notch)d).AdvanceOutline((double)e.NewValue)));
    void SetupMotion(){
        Content=surface;surface.Children.Add(Glass);surface.Children.Add(edgeBridge);
        surface.Children.Add(water);water.Request=TogglePrivacy;surface.Children.Add(frame);
        frame.Clip=Geometry.Empty;frame.Children.Add(outgoing);frame.Children.Add(shell);
        page.RenderTransform=pageOffset;
        var depart=new TransformGroup();
        depart.Children.Add(exitOffset);depart.Children.Add(contentLift);
        outgoing.RenderTransform=depart;
        System.Windows.Input.KeyboardNavigation.SetTabNavigation(outgoing,System.Windows.Input.KeyboardNavigationMode.None);
        shell.RenderTransform=contentLift;
        // Keep the rim on the moving edge while the content is laid out only once.
        rim.RenderTransform=lift;rim.Child=glint;
        frame.Children.Add(glimmer);
        SetupHighlight();
        frame.Children.Add(rim);
    }
    void PaintOutline(double f)
    {
        sampledPhase=f;
        var value=currentOutline=SampleOutline(f);
        double h=value.Height,u=value.Round;
        double y=CapsuleGap*Contour.Lift(u);
        double mid=(frame.ActualWidth>0?frame.ActualWidth:Width)/2;
        water.Follow(mid+value.Width*.5-Shoulder,y,h,value.Visible);
        if(lift.Y!=y)lift.Y=y;
        // The outline can still be lifting after the text has landed.
        // Keep both pages on device pixels without stepping the vector rim.
        double textY=y;
        if(y>0&&y<CapsuleGap){
            double pitch=VisualTreeHelper.GetDpi(frame).DpiScaleY*surfaceScale;
            textY=Math.Round(y*pitch)/pitch;
        }
        if(contentLift.Y!=textY)contentLift.Y=textY;
        if(songLinks.Count>0)MoveSong(f);
        if(footer!=null)FollowFooter(h,f);
        if(frame.Opacity!=value.Visible)frame.Opacity=value.Visible;
        if(end.Height>0&&glint.Kind!=LightKind.Off){
            double sx=(value.Width-2*Shoulder)/(end.Width-2*Shoulder);
            double sy=h/end.Height;
            if(rimScale.ScaleX!=sx)rimScale.ScaleX=sx;
            if(rimScale.ScaleY!=sy)rimScale.ScaleY=sy;
            // Keep a subtle line while the old and new curvatures differ most.
            double fit=Math.Min(Math.Min(sx,sy),1/Math.Max(1,Math.Max(sx,sy)));
            double tone=.24+.76*Soften((fit-.23)/.74);
            if(rim.Opacity!=tone)rim.Opacity=tone;
        }else if(rimScale.ScaleX!=1||rimScale.ScaleY!=1||rim.Opacity!=1){
            rimScale.ScaleX=rimScale.ScaleY=1;rim.Opacity=1;
        }
        if(h<.5||value.Visible<.003){frame.Clip=Geometry.Empty;StyleCapsule(Geometry.Empty,0,0,0);return;}
        double left=mid-value.Width/2+Shoulder,right=2*mid-left;
        var outline=new Contour(h,Shoulder);
        double bottom=y+h,r=outline.Radius;
        outline.Shoulder(u,out double dx,out double dy);
        var g=new StreamGeometry();
        using(var c=g.Open()){
            c.BeginFigure(new(left+dx,y),true,true);
            c.LineTo(new(right-dx,y),true,false);
            outline.Bend(new(right-dx,y),new(right,y),new(right,y+dy)).Append(c);
            c.LineTo(new(right,bottom-r),true,false);
            outline.Bend(new(right,bottom-r),new(right,bottom),new(right-r,bottom)).Append(c);
            c.LineTo(new(left+r,bottom),true,false);
            outline.Bend(new(left+r,bottom),new(left,bottom),new(left,bottom-r)).Append(c);
            c.LineTo(new(left,y+dy),true,false);
            outline.Bend(new(left,y+dy),new(left,y),new(left+dx,y)).Append(c);
        }
        g.Freeze();frame.Clip=g;StyleCapsule(g,u,value.Visible,h);
    }
    void Resize(double width,double height,bool motion,long requested=0){
        bool hidden=shape==Shape.Hidden;
        bool capsule=shape==Shape.Panel||prefs.Floating;
        double w=hidden?92:Math.Ceiling(width)+2*Shoulder;
        double h=hidden?0:Math.Ceiling(height);
        var next=new Outline(w,h,capsule?1:0,hidden?0:1);
        UpdateEdge(w);
        SyncPrivacy(motion);
        SyncLight(motion&&end!=next&&glint.Kind!=CurrentLight());
        if(next==end&&motion){FollowFooter(currentOutline.Height,sampledPhase);return;}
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
        if(!run){
            ReleaseFrameTiming();
            BeginAnimation(PhaseProperty,null);
            PaintOutline(1);frame.Visibility=hidden?Visibility.Collapsed:Visibility.Visible;
            if(hidden)page.Child=null;
            return;
        }
        PlanMotion(from,next,vx,vy);
        CarryHighlight();
        // WPF attaches the clock at the next composition pass. Count the
        // work already spent building this view, and avoid an extra duplicate
        // rest frame. Bound the lead even on a cold layout or a busy desktop.
        double elapsed=requested==0?0:System.Diagnostics.Stopwatch.GetElapsedTime(requested).TotalMilliseconds;
        // At rest start with about one physical pixel of movement rather
        // than a sub-pixel duplicate. Never skip the turn on a reversal.
        bool turning=Math.Max(Math.Abs(vx),Math.Abs(vy))>.15;
        double lead=turning?Math.Clamp(elapsed,1.3,3.2):Math.Clamp(elapsed,3,8.6);
        if(!turning){
            double pixel=.87/VisualTreeHelper.GetDpi(this).DpiScaleY;
            while(lead<9.6&&Math.Max(Math.Abs(vertical.At(lead/motionMs)-from.Height),
                Math.Abs(horizontal.At(lead/motionMs)-from.Width))<pixel)lead+=.6;
        }
        BeginFrameTiming(lead);
        var phase=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(motionMs)){
            BeginTime=TimeSpan.FromMilliseconds(-lead),FillBehavior=FillBehavior.Stop};
        phase.Completed+=(_,_)=>{
            if(id!=motionId||closing)return;
            ReleaseFrameTiming();
            start=end;
            BeginAnimation(PhaseProperty,null);
            if(sampledPhase!=1)PaintOutline(1);
            if(hidden){frame.Visibility=Visibility.Collapsed;page.Child=null;}
        };
        BeginAnimation(PhaseProperty,phase,HandoffBehavior.SnapshotAndReplace);
        PaintOutline(0);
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
