using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    // Share one linear clock between a marker and the version of it recreated
    // during a media refresh. Neither a control nor the previous page is kept.
    sealed class MarkerPath
    {
        readonly SpringAxis travel;
        readonly double ms,width,rate,pull;
        public readonly double Destination;
        public readonly AnimationClock Clock;
        public MarkerPath(MarkerState old,double end){
            Destination=end;
            double distance=Math.Clamp(Math.Abs(end-old.Center)/267,0,1);
            ms=181+97*Math.Sqrt(distance);
            width=old.Scale;
            rate=old.StretchSpeed;
            pull=1+.216*Math.Sqrt(distance);
            travel=new(old.Center,end,ms,.704,Math.Min(distance*13,1.08+1.03*distance),old.Speed);
            Clock=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(ms)){FillBehavior=FillBehavior.Stop}.CreateClock();
        }
        public double Center(double t)=>travel.At(t);
        public double Speed(double t)=>travel.Speed(t);
        public (double value,double rate) Scale(double t){
            // A short pull, a softer compression on arrival, and one settle.
            // Carry the incoming width derivative only through the first pull.
            const double peak=.326,land=.71;
            if(t>=1)return (1,0);
            double a,b,from,to;
            if(t<peak){a=0;b=peak;from=width;to=pull;}
            else if(t<land){a=peak;b=land;from=pull;to=.981;}
            else {a=land;b=1;from=.981;to=1;}
            double u=(t-a)/(b-a),v=1-u;
            double value=from+(to-from)*Ease(u);
            double speed=(to-from)*6*u*v/((b-a)*ms);
            if(t<peak){
                value+=rate*peak*ms*u*v*v*v;
                speed+=rate*v*v*(1-4*u);
            }
            return (value,speed);
        }
    }
    readonly record struct MarkerState(double Center,double Speed,double Scale,double StretchSpeed,
        Color Color,MarkerPath? Path);

    // The moving material is drawn behind four stationary labels. It can
    // change shape without changing the size or position of a click target.
    sealed class NavigationRail : StackPanel
    {
        static readonly DependencyProperty Phase=DependencyProperty.Register("Transit",typeof(double),
            typeof(NavigationRail),new PropertyMetadata(1d,(d,e)=>((NavigationRail)d).Move((double)e.NewValue)));
        static readonly Brush lip=CreateLip();
        static Brush CreateLip(){
            var shade=new LinearGradientBrush(Color.FromArgb(0,6,6,8),Ink.Color,new Point(0,0),new Point(0,1));
            shade.Freeze();
            return shade;
        }
        readonly TranslateTransform center;
        readonly ScaleTransform stretch=new(1,1,0,16);
        readonly SolidColorBrush color;
        readonly MarkerPath? path;
        double stretchSpeed;
        public double MarkerSpeed{get;private set;}
        public double MarkerCenter=>center.X;
        public double StretchX=>stretch.ScaleX;
        public Color Tone=>color.Color;
        public bool HasMarker {get;}
        public MarkerState Snapshot()=>new(MarkerCenter,MarkerSpeed,StretchX,stretchSpeed,Tone,
            path?.Clock.CurrentState==ClockState.Active?path:null);
        public NavigationRail(int index,SolidColorBrush fill,MarkerState? previous,bool moving){
            // Rounding four 85 DIP buttons independently moves the last tab
            // away from the ink by several pixels at fractional DPI.
            UseLayoutRounding=false;
            SnapsToDevicePixels=true;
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
            if(old.Color!=fill.Color)color.BeginAnimation(SolidColorBrush.ColorProperty,
                new ColorAnimation(old.Color,fill.Color,TimeSpan.FromMilliseconds(166)){
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop});
            if(old.Path is {} active&&active.Destination==destination)path=active;
            else if(Math.Abs(destination-old.Center)>.001||Math.Abs(old.Scale-1)>.0001||Math.Abs(old.Speed)>.001)
                path=new MarkerPath(old,destination);
            if(path==null)return;
            Move(path.Clock.CurrentProgress??0);
            ApplyAnimationClock(Phase,path.Clock);
        }
        void Move(double t){
            if(path==null)return;
            center.X=path.Center(t);MarkerSpeed=path.Speed(t);
            (stretch.ScaleX,stretchSpeed)=path.Scale(t);
            stretch.ScaleY=1-(stretch.ScaleX-1)*.19;
        }
        protected override void OnRender(DrawingContext dc){
            base.OnRender(dc);
            // The footer slides over content as the panel changes height.
            // Its opaque lip also shields the controls under it from clicks.
            dc.DrawRectangle(lip,null,new Rect(-20,-17,FullWidth+40,5.5));
            // Padding varies slightly with per-monitor rounding. Overdraw
            // under the window clip so no row escapes at the lower edge.
            dc.DrawRectangle(Ink,null,new Rect(-20,-13,FullWidth+40,68));
            dc.DrawRectangle(Line,null,new Rect(0,-9,FullWidth,1));
            if(!HasMarker)return;
            dc.PushTransform(center);
            dc.PushTransform(stretch);
            dc.DrawRoundedRectangle(color,null,new Rect(-42.5,0,85,32),10,10);
            dc.Pop();dc.Pop();
        }
    }
    // A panel occupies its final layout slot immediately, while the bottom
    // edge is still travelling. Move only the footer and any trailing cards,
    // never trigger a per-frame measure or retain the old page.
    double previousPage,footerShift,footerFrom;
    TranslateTransform? footer;
    RectangleGeometry? pageBoundary;
    void PlaceFooter(bool moving,double body,double tail,double newHeight){
        double old=previousPage;
        bool follow=shape==Shape.Panel&&navigationRail!=null&&moving&&Animate&&!receivingDrop&&
            old>0&&(footer!=null||Math.Abs(old-body)>.1);
        previousPage=shape==Shape.Panel?body:0;
        if(!follow){ReleaseFooter();return;}
        footer??=new TranslateTransform();
        if(end.Height!=newHeight||Math.Abs(old-body)>.01){
            // A card may arrive or expire while the body is moving. Preserve
            // the page boundary that the user can currently see. Pay back
            // only the difference in the trailing area over the next stroke.
            double visible=old+footer.Y;
            footerShift=(visible-body)-(currentOutline.Height-newHeight);
            footerFrom=end.Height==newHeight?sampledPhase:0;
        }
        navigationRail!.RenderTransform=footer;
        if(tail>0)notices.RenderTransform=footer;
        if((tail>0||Math.Abs(footerShift)>1.5)&&pageBoundary==null)
            page.Clip=pageBoundary=new RectangleGeometry();
        shell.ClipToBounds=false;
    }
    void FollowFooter(double height,double phase){
        if(footer==null)return;
        if(phase>=1||shape!=Shape.Panel){ReleaseFooter();return;}
        double u=(phase-footerFrom)/Math.Max(.001,1-footerFrom);
        double correction=footerShift*(1-Ease(u/.663));
        footer.Y=Math.Max(109-previousPage,height-end.Height+correction);
        FollowForecast(footer.Y);
        // Only the current page may paint above the card. Keep the seam
        // opaque when a tall list is sliding out of the way.
        if(pageBoundary!=null)pageBoundary.Rect=new Rect(-2,-2,HostWidth+4,previousPage+footer.Y+3);
    }
    void ReleaseFooter(){
        SettleForecast();
        if(footer==null)return;
        footer.Y=0;
        if(navigationRail?.RenderTransform==footer)navigationRail.ClearValue(RenderTransformProperty);
        if(notices.RenderTransform==footer)notices.ClearValue(RenderTransformProperty);
        if(pageBoundary!=null){page.ClearValue(ClipProperty);pageBoundary=null;}
        if(songLinks.Count==0)shell.ClipToBounds=true;
        footer=null;
        footerShift=footerFrom=0;
    }
    NavigationRail? navigationRail;
    MarkerState? markerSource;
    bool navigating;
    View previousTab;
    void CaptureNavigation(Shape before,bool motion){
        bool panel=motion&&Animate&&before==Shape.Panel&&shape==Shape.Panel&&!receivingDrop;
        if(!panel){ReleaseFooter();previousPage=0;}
        navigating=panel&&view!=lastView;
        previousTab=lastView;
        markerSource=panel&&navigationRail is {HasMarker:true} rail?
            rail.Snapshot():null;
        navigationRail=null;
    }
    void PresentPanel(FrameworkElement header,StackPanel panel,View selected){
        if(!navigating)return;
        int from=(int)previousTab,to=(int)selected;
        bool horizontal=from<4&&to<4&&from!=to;
        // No old clipboard entries, message text or file names are retained.
        // Keep the header tools and nav hit zones fixed during a page change.
        Arrival(header,1.65,162,.63);
        double side=horizontal?Math.Sign(to-from)*8:0;
        for(int k=2;k<panel.Children.Count;k++){
            if(panel.Children[k] is not FrameworkElement section||section.HasAnimatedProperties||
               !section.RenderTransform.Value.IsIdentity)continue;
            if(section.Height==1){
                BeginCue(section,OpacityProperty,Travel(.34,1,172,Dissolve));
                continue;
            }
            int row=(k-2)/2;
            // Let secondary weather and task rows settle just behind the
            // lead row. Keep the delays short even on a tall music page.
            double y=(horizontal?1.25:4.5)+row*1.6;
            Arrival(section,y,194+row*12,.5-row*.052,Math.Min(34,18*row),side/(1+row*.29));
        }
    }
}
