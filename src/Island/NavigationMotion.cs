using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    // The capsule moves behind the four stationary buttons. Its center follows
    // a continuous path even if another tab is clicked while it is stretching.
    sealed class NavigationRail : StackPanel
    {
        readonly TranslateTransform center;
        readonly ScaleTransform stretch=new();
        readonly SolidColorBrush color;
        public double MarkerCenter=>center.X;
        public double StretchX=>stretch.ScaleX;
        public Color Tone=>color.Color;
        public bool HasMarker {get;}
        public NavigationRail(int index,SolidColorBrush fill,MarkerState? previous,bool moving){
            Orientation=Orientation.Horizontal;
            HasMarker=index is >=0 and <4;
            double destination=42.5+89*index;
            center=new TranslateTransform(destination,0);
            color=new SolidColorBrush(fill.Color);
            if(!moving||!HasMarker)return;
            if(previous is not {} old){
                color.BeginAnimation(Brush.OpacityProperty,Travel(.38,1,152,Dissolve));
                return;
            }
            double delta=destination-old.Center;
            if(old.Color!=fill.Color)color.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(old.Color,fill.Color,TimeSpan.FromMilliseconds(166)){
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop});
            if(Math.Abs(delta)<.1&&Math.Abs(old.Scale-1)<.003)return;
            double distance=Math.Min(1,Math.Abs(delta)/267);
            double ms=206+75*distance;
            center.X=old.Center;
            var arc=Travel(old.Center,destination,ms,Curve(.255,.12,.26,1),Math.Sign(delta)*(1.1+distance*1.3));
            arc.FillBehavior=FillBehavior.HoldEnd;
            arc.Completed+=(_,_)=>{
                center.X=destination;
                center.BeginAnimation(TranslateTransform.XProperty,null);
            };
            center.BeginAnimation(TranslateTransform.XProperty,arc);
            var pull=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
            pull.KeyFrames.Add(new DiscreteDoubleKeyFrame(old.Scale,TimeSpan.Zero));
            pull.KeyFrames.Add(new SplineDoubleKeyFrame(1+.26*distance,AtMs(ms*.27),Float));
            pull.KeyFrames.Add(new SplineDoubleKeyFrame(.973,AtMs(ms*.71),Dissolve));
            pull.KeyFrames.Add(new SplineDoubleKeyFrame(1,AtMs(ms),Land));
            stretch.BeginAnimation(ScaleTransform.ScaleXProperty,pull);
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            if(!HasMarker)return;
            dc.PushTransform(center);
            dc.PushTransform(stretch);
            dc.DrawRoundedRectangle(color,null,new Rect(-42.5,0,85,32),10,10);
            dc.Pop();dc.Pop();
        }
    }
    readonly record struct MarkerState(double Center,double Scale,Color Color);
    NavigationRail? navigationRail;
    MarkerState? markerSource;
    bool navigating;
    View previousTab;
    void CaptureNavigation(Shape before,bool motion){
        bool panel=motion&&Animate&&before==Shape.Panel&&shape==Shape.Panel&&!receivingDrop;
        navigating=panel&&view!=lastView;
        previousTab=lastView;
        markerSource=panel&&navigationRail is {HasMarker:true} rail?
            new MarkerState(rail.MarkerCenter,rail.StretchX,rail.Tone):null;
        navigationRail=null;
    }
    void PresentPanel(FrameworkElement header,FrameworkElement body,View selected){
        if(!navigating)return;
        int from=(int)previousTab,to=(int)selected;
        bool horizontal=from<4&&to<4&&from!=to;
        // No old clipboard entries, message text or file names are retained.
        // Keep the header tools and nav hit zones fixed during a page change.
        Arrival(header,2.2,154,.64);
        if(!body.HasAnimatedProperties&&body.RenderTransform.Value.IsIdentity)
            Arrival(body,horizontal?0:5,200,.5,0,horizontal?Math.Sign(to-from)*10:0);
    }
}
