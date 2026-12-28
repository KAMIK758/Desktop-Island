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
    readonly Border glint=new(){Visibility=Visibility.Collapsed,IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Bottom,
        Height=1.8,CornerRadius=new(1),Margin=new(0,0,0,1)};
    readonly TranslateTransform sweep=new();
    double sweepWidth;
    readonly record struct Outline(double Width,double Height,double Round,double Visible);
    Outline start,end,currentOutline;
    int motionId;
    static readonly DependencyProperty PhaseProperty=DependencyProperty.Register(
        "Phase",typeof(double),typeof(Notch),new PropertyMetadata(1d,(d,e)=>((Notch)d).PaintOutline((double)e.NewValue)));
    void SetupMotion(){
        Content=frame;frame.Clip=Geometry.Empty;frame.Children.Add(shell);
        shell.RenderTransform=lift;
        glint.RenderTransform=sweep;
        glint.Background=new LinearGradientBrush(new GradientStopCollection {
            new(Colors.Transparent,0),new(Color.FromArgb(84,99,208,199),.34),
            new(Color.FromArgb(150,126,228,210),.55),new(Color.FromArgb(64,123,189,237),.77),new(Colors.Transparent,1)
        },new Point(0,0),new Point(1,0));
        shell.Children.Add(glint);
    }
    void PendingLight(double width,bool show){
        bool run=show&&Animate;
        double span=show?Math.Max(24,width-2*Shoulder-18):0;
        if(sweepWidth==span&&run==sweep.HasAnimatedProperties)return;
        sweepWidth=span;
        sweep.BeginAnimation(TranslateTransform.XProperty,null);
        glint.Visibility=show?Visibility.Visible:Visibility.Collapsed;
        if(!show)return;
        glint.Width=Math.Min(76,span*.58);sweep.X=0;
        if(run){
            double edge=(span-glint.Width)*.5;
            var slide=new DoubleAnimation(-edge,edge,TimeSpan.FromSeconds(2.9)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever};
            Timeline.SetDesiredFrameRate(slide,24);
            sweep.BeginAnimation(TranslateTransform.XProperty,slide);
        }
    }
    void PaintOutline(double f)
    {
        double L(double a,double b)=>a+(b-a)*f;
        var value=currentOutline=new(L(start.Width,end.Width),L(start.Height,end.Height),L(start.Round,end.Round),L(start.Visible,end.Visible));
        double h=value.Height,u=value.Round;
        double y=8*u;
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
        PendingLight(w,!hidden&&!logic.Quiet&&logic.Pending.Count>0);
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
        var ms=hidden?125:from.Visible<.95?175:h>from.Height?240:180;
        var motionCurve=new QuarticEase{EasingMode=EasingMode.EaseOut};
        PaintOutline(0);
        var phase=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(ms)){EasingFunction=motionCurve,FillBehavior=FillBehavior.Stop};
        phase.Completed+=(_,_)=>{
            if(id!=motionId||closing)return;
            PaintOutline(1);
            if(hidden){frame.Visibility=Visibility.Collapsed;page.Child=null;}
        };
        BeginAnimation(PhaseProperty,phase);
        if(!hidden&&Math.Abs(from.Height-h)>16)
            content.BeginAnimation(OpacityProperty,new DoubleAnimation(.25,1,TimeSpan.FromMilliseconds(ms*.8)){
                EasingFunction=motionCurve,FillBehavior=FillBehavior.Stop});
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
