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
    static readonly SolidColorBrush Amber=B("#FFA14C"),Coral=B("#FF7970");
    long previewLightUntil;
    bool PreviewingLight=>leader.previewLightUntil>Now;
    LightKind CurrentLight(){
        if(shape==Shape.Hidden)return LightKind.Off;
        if(PreviewingLight)return LightKind.Notification;
        if(logic.Quiet)return LightKind.Off;
        if(logic.HasChats)return LightKind.Notification;
        if(logic.TimerDone!=null)return LightKind.Timer;
        if(logic.Reminder!=BreakType.None)return LightKind.Wellness;
        if(logic.CompletionUntil>Now)return LightKind.Completed;
        if(agent.NeedsInput)return LightKind.Waiting;
        return agent.Working?LightKind.Codex:LightKind.Off;
    }
    void SyncLight(bool transition=false){
        var kind=CurrentLight();
        glint.Configure(kind,shape==Shape.Panel||prefs.Floating,prefs.LightLevel,Animate,Shoulder,transition,
            kind==LightKind.Completed?logic.CompletionUntil:0);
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
        Content=surface;surface.Children.Add(edgeBridge);surface.Children.Add(frame);
        frame.Clip=Geometry.Empty;frame.Children.Add(outgoing);frame.Children.Add(shell);
        outgoing.RenderTransform=lift;
        shell.RenderTransform=lift;
        shell.Children.Add(glint);
    }
    void PaintOutline(double f)
    {
        double L(double a,double b)=>a+(b-a)*Math.Clamp(f,0,1);
        double Size(double a,double b)=>L(a,b)+Math.Clamp((b-a)*Math.Max(0,f-1),-Math.Min(3,b*.09),4);
        var value=currentOutline=f==1?end:new(Math.Min(Width,Size(start.Width,end.Width)),Math.Min(Height-CapsuleGap,Size(start.Height,end.Height)),L(start.Round,end.Round),L(start.Visible,end.Visible));
        double h=value.Height,u=value.Round;
        double y=CapsuleGap*u;
        lift.Y=y;
        frame.Opacity=value.Visible;
        if(h<.5||value.Visible<.003){frame.Clip=Geometry.Empty;return;}
        double mid=(frame.ActualWidth>0?frame.ActualWidth:Width)/2;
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
        g.Freeze();frame.Clip=g;
    }
    void Resize(double width,double height,bool motion){
        bool hidden=shape==Shape.Hidden;
        bool capsule=shape==Shape.Panel||prefs.Floating;
        double w=hidden?92:Math.Ceiling(width)+2*Shoulder;
        double h=hidden?0:Math.Ceiling(height);
        var next=new Outline(w,h,capsule?1:0,hidden?0:1);
        UpdateEdge(w);
        leader.UpdateMaintenanceRate();
        SyncLight(motion&&end!=next);
        if(next==end&&motion)return;
        var from=currentOutline;
        bool run=motion&&Animate&&from.Width>0&&from!=next;
        int id=++motionId;
        BeginAnimation(PhaseProperty,null);
        start=from;end=next;
        frame.IsHitTestVisible=!hidden;
        if(!hidden){
            frame.Visibility=Visibility.Visible;
            shell.Width=w;shell.Height=h;
        }
        content.BeginAnimation(OpacityProperty,null);
        if(!run){
            PaintOutline(1);frame.Visibility=hidden?Visibility.Collapsed:Visibility.Visible;
            if(hidden)page.Child=null;
            return;
        }
        bool spring=!hidden&&from.Visible>=.99&&Math.Abs(h-from.Height)>21;
        var ms=hidden?125:from.Visible<.95?175:spring?(h>from.Height?260:205):205;
        PaintOutline(0);
        var phase=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(ms)){
            EasingFunction=spring?new BackEase{Amplitude=.80,EasingMode=EasingMode.EaseOut}:new CubicEase{EasingMode=EasingMode.EaseOut},
            FillBehavior=FillBehavior.Stop};
        phase.Completed+=(_,_)=>{
            if(id!=motionId||closing)return;
            start=end;
            BeginAnimation(PhaseProperty,null);
            PaintOutline(1);
            if(hidden){frame.Visibility=Visibility.Collapsed;page.Child=null;}
        };
        BeginAnimation(PhaseProperty,phase);
        if(!hidden&&outgoing.Child==null&&Math.Abs(from.Height-h)>16)
            content.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(ms*.8)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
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
