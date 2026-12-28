using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Shapes;
using Path=System.Windows.Shapes.Path;

namespace Island;

internal partial class Notch
{
    static class SkyPaint
    {
        static Brush Blend(string a,string b,string c,double middle=.51){
            var paint=new LinearGradientBrush(new GradientStopCollection{
                new(B(a).Color,0),new(B(b).Color,middle),new(B(c).Color,1)},90);
            paint.Freeze();return paint;
        }
        public static readonly Brush Day=Blend("#FAFDFF","#DBECFF","#9FC5F4",.56),
            Night=Blend("#E5EBFF","#BECFF2","#839FD8",.58),
            Storm=Blend("#EBF5FF","#BACDE9","#819ECB",.56),
            Sun=Blend("#FFF2A7","#FFCB57","#FF963A",.47),
            Moon=Blend("#FFFCDA","#FFF0BB","#F5D593"),
            Mist=Blend("#F3F8FF","#E2EBFA","#B9CBE8");
        public static readonly SineEase Sine=Smooth();
        static SineEase Smooth(){
            var sine=new SineEase{EasingMode=EasingMode.EaseInOut};sine.Freeze();return sine;
        }
    }

    // Use the same phase for the initial paint and the timelines. Loaded
    // can arrive a composition later, particularly after moving across DPIs.
    sealed class SkyClock
    {
        public int Code {get;}
        public bool Day {get;}
        public List<SkyLayer> Layers {get;}
        public SkyClock(Reading reading){
            Code=reading.Code;
            Day=reading.Day;
            Layers=DrawSky(reading,this);
        }
        readonly double stamp=VisualTime;
        readonly List<(Animatable Target,DependencyProperty Property,AnimationTimeline Clock,double Offset,double Period)> motions=new(18);
        public void Cycle(Animatable obj,DependencyProperty property,double low,double high,
            double duration,double offset=0,bool mirror=true){
            double period=mirror?duration*2:duration;
            double t=((stamp+offset)%period)/duration;
            if(mirror)t=(1-Math.Cos(Math.PI*t))*.5;
            obj.SetValue(property,low+(high-low)*t);
            var clock=new DoubleAnimation(low,high,TimeSpan.FromMilliseconds(duration)){
                RepeatBehavior=RepeatBehavior.Forever,EasingFunction=mirror?SkyPaint.Sine:null};
            clock.AutoReverse=mirror;
            motions.Add((obj,property,clock,offset,period));
        }
        public void Light(Brush brush,double duration,double offset,params (double At,double Level)[] knots){
            double t=((stamp+offset)%duration)/duration;
            var clock=new DoubleAnimationUsingKeyFrames{RepeatBehavior=RepeatBehavior.Forever};
            var prev=knots[0];double initial=prev.Level;
            clock.KeyFrames.Add(new DiscreteDoubleKeyFrame(prev.Level,TimeSpan.Zero));
            for(int k=1;k<knots.Length;k++){
                var next=knots[k];
                if(t>=prev.At&&t<=next.At)
                    initial=prev.Level+(next.Level-prev.Level)*SkyPaint.Sine.Ease((t-prev.At)/(next.At-prev.At));
                clock.KeyFrames.Add(new EasingDoubleKeyFrame(next.Level,AtMs(next.At*duration),SkyPaint.Sine));
                prev=next;
            }
            brush.Opacity=Math.Clamp(initial,0,1);
            motions.Add((brush,Brush.OpacityProperty,clock,offset,duration));
        }
        int attached;
        // Building the second monitor can take longer than a frame at
        // startup. Reuse pending layers until the last view really leaves.
        public bool Current {get;private set;}=true;
        public void Connect(Canvas canvas){
            bool joined=false;
            canvas.Loaded+=(_,_)=>{
                if(joined)return;
                joined=true;
                if(++attached!=1)return;
                Current=true;
                double start=VisualTime;
                foreach(var (obj,dp,clock,offset,period) in motions){
                    clock.BeginTime=TimeSpan.FromMilliseconds(-((start+offset)%period));
                    obj.BeginAnimation(dp,clock);
                }
            };
            canvas.Unloaded+=(_,_)=>{
                if(!joined)return;
                joined=false;
                if(--attached!=0)return;
                Current=false;
                foreach(var item in motions)item.Target.BeginAnimation(item.Property,null);
            };
        }
    }

    // A weather symbol is drawn in a fixed 40-unit space. Each monitor
    // has its own controls and hit targets. Only the vector resources are
    // shared: these must never retain controls, events or screen coordinates.
    readonly record struct SkyLayer(Geometry? Data,Brush Paint,double Weight,Transform? Motion=null,
        double Left=double.NaN,double Top=double.NaN,double Diameter=0){
        public void AddTo(Canvas canvas){
            FrameworkElement node=Data==null?
                new Ellipse{Width=Diameter,Height=Diameter,Fill=Paint}:
                new Path{Data=Data,Fill=Weight==0?Paint:null,Stroke=Weight==0?null:Paint,StrokeThickness=Weight,
                    StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,StrokeLineJoin=PenLineJoin.Round};
            node.IsHitTestVisible=false;
            if(Motion!=null)node.RenderTransform=Motion;
            if(!double.IsNaN(Left))Canvas.SetLeft(node,Left);
            if(!double.IsNaN(Top))Canvas.SetTop(node,Top);
            canvas.Children.Add(node);
        }
    }
    // A mounted canvas owns its clock. The host is only a rendezvous point
    // for the other display and never extends the lifetime of the resources.
    WeakReference<SkyClock>? visibleSky;
    FrameworkElement WeatherArt(Reading? r,double size,bool expanded=false){
        if(r==null)return Icon("\uE9CA",size*.86,Gold);
        var c=new Canvas{Width=40,Height=40};
        bool active=Animate&&(expanded||size>=22);
        if(expanded||active)c.Tag="WeatherMotion";
        if(active){
            if(leader.visibleSky is not {} held||!held.TryGetTarget(out var sky)||
                sky.Code!=r.Code||sky.Day!=r.Day||!sky.Current){
                sky=new(r);
                leader.visibleSky=new(sky);
            }
            foreach(var layer in sky.Layers)layer.AddTo(c);
            sky.Connect(c);
        }else foreach(var layer in DrawSky(r,null))layer.AddTo(c);
        var icon=new Viewbox{Child=c,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
        return size>=22?React(icon):icon;
    }

    static List<SkyLayer> DrawSky(Reading r,SkyClock? motion){
        var layers=new List<SkyLayer>(8);
        int code=r.Code;
        bool clear=code==0,veil=code==1,fog=code is 45 or 48;
        void ShapeInk(string data,Brush brush,double thickness=0,Transform? move=null)=>
            layers.Add(new(WeatherGlyph(data),brush,thickness,move));
        void Dot(double x,double y,double d,Brush paint)=>layers.Add(new(null,paint,0,null,x-d/2,y-d/2,d));
        if(code<=2){
            double center=clear?20:14;
            if(motion!=null){
                var glow=new RadialGradientBrush(r.Day?Color.FromArgb(168,255,195,65):
                    Color.FromArgb(113,150,186,255),Colors.Transparent);
                Dot(center,center,center*2,glow);
                motion.Cycle(glow,Brush.OpacityProperty,.32,.91,2320);
            }
            if(r.Day){
                if(clear){
                    var spin=new RotateTransform(0,20,20);
                    ShapeInk("M20,2 L20,6 M20,34 L20,38 M2,20 L6,20 M34,20 L38,20 M7.3,7.3 L10.1,10.1 M29.9,29.9 L32.7,32.7 M7.3,32.7 L10.1,29.9 M29.9,10.1 L32.7,7.3",Gold,2.55,spin);
                    motion?.Cycle(spin,RotateTransform.AngleProperty,0,360,47600,0,false);
                }else if(veil){
                    ShapeInk("M14,1.5 L14,3.1 M1.5,14 L3.1,14 M4.7,4.7 L6,6 M22.3,5.5 L23.8,4 M4.7,23.3 L6,22",Gold,2.1);
                }
                Dot(center,center,clear?21.4:veil?16.8:18,SkyPaint.Sun);
            }else{
                ShapeInk(clear?"M24.5,3.5 A16.5,16.5 0 1 0 36.2,25.5 C22.8,31.4 11.2,16.6 24.5,3.5 Z":
                    "M19.8,3 A11,11 0 1 0 26,18 Q11.4,21.4 19.8,3 Z",SkyPaint.Moon);
                if(clear||veil){
                    var pearl=new SolidColorBrush(Color.FromRgb(255,245,205));
                    ShapeInk(clear?"M29,4 Q29.4,9.2 34.5,9.7 Q29.5,10.2 29,15.4 Q28.5,10.2 23.5,9.7 Q28.4,9.2 29,4 Z":
                        "M24.8,3 Q25.4,6.2 28.5,6.5 Q25.4,6.9 24.8,10.3 Q24.4,7 21,6.5 Q24.4,6.1 24.8,3 Z",pearl);
                    motion?.Cycle(pearl,Brush.OpacityProperty,.43,1,1620,865);
                    if(clear)Dot(35.2,17.1,2.1,B("#FCEAB4"));
                }
            }
        }
        if(!clear){
            double y=code switch{2=>6,3=>4,_=>0};
            var drift=new TranslateTransform(0,y);
            ShapeInk(veil?
                "M14,33.7 A6.2,6.2 0 0 1 13.8,21.3 A8.9,8.9 0 0 1 31,21.5 A6.1,6.1 0 0 1 31,33.7 Z":
                "M10,26 A7,7 0 0 1 11,12 A10,10 0 0 1 31,13 A6.5,6.5 0 0 1 31,26 Z",
                code>=95?SkyPaint.Storm:!r.Day?SkyPaint.Night:fog?SkyPaint.Mist:SkyPaint.Day,0,drift);
            motion?.Cycle(drift,TranslateTransform.XProperty,-1.4,1.4,2850);
            motion?.Cycle(drift,TranslateTransform.YProperty,y-.46,y+.56,2110,535);
            if(fog){
                for(int k=0;k<2;k++){
                    var haze=new TranslateTransform();
                    ShapeInk(k==0?"M7,30 L29,30":"M12,35 L33,35",k==0?B("#CDDAF1"):B("#91ABD2"),2.5,haze);
                    motion?.Cycle(haze,TranslateTransform.XProperty,-2,2,2410+260*k,2130*k);
                }
            }else if(code>=95){
                var bolt=new SolidColorBrush(Color.FromRgb(255,205,82));
                ShapeInk("M18.5,22.6 L27.7,22.6 21.1,29.6 25.6,29.6 12.7,39.5 16.9,32.1 12.8,32.1 Z",bolt);
                motion?.Light(bolt,3890,680,(0,.76),(.22,.69),(.286,1),(.369,.78),(.447,.94),(.62,.8),(1,.76));
            }else if(code>=51)Precipitation(layers,code,motion);
        }
        return layers;
    }

    static void Precipitation(List<SkyLayer> layers,int code,SkyClock? motion){
        bool snow=code is 71 or 73 or 75 or 77 or 85 or 86;
        bool heavy=code is 55 or 57 or 65 or 67 or 75 or 82 or 86;
        bool fine=code is 51 or 53 or 56;
        int count=motion==null?3:snow?6:heavy?5:4;
        double period=snow?(heavy?1550:1890):heavy?692:fine?1050:848;
        // Interlace neighbours. The phases are locked in each group so the
        // entire shower can never disappear between two cycles.
        for(int i=0;i<count;i++){
            double slot=count switch{6=>(i%2)*3+i/2,5=>i*3%5,_=>i*3%4};
            double offset=(slot+.275)*period/count;
            double x=motion==null?10+i*10:snow?5.4+5.1*i:10.7+22.8*i/(count-1);
            var tint=new SolidColorBrush(snow?Color.FromRgb(223,241,255):
                i%2==0?Color.FromRgb(132,195,255):Color.FromRgb(187,224,255));
            var slide=new TranslateTransform(0,motion==null?(i==1?32.4:29.5):25);

            if(snow){
                double d=motion==null?4.9:i%2==0?3.1:2.35;
                if(motion!=null&&i is 2 or 5){
                    layers.Add(new(WeatherGlyph("M1.8,-.2 L1.8,3.8 M.1,.8 L3.5,2.8 M.1,2.8 L3.5,.8"),tint,1.07,slide,x-d*.5));
                }else layers.Add(new(null,tint,0,slide,x-d*.5,0,d));
                motion?.Cycle(slide,TranslateTransform.YProperty,24.65,35.8,period,offset,false);
                motion?.Cycle(slide,TranslateTransform.XProperty,-1.7,1.7,1210+i*66,i*369);
            }else{
                var stroke=WeatherGlyph(fine?"M0,0 L-1,2.5":heavy||motion==null?"M0,0 L-2.3,5.1":
                    i%2==0?"M0,0 L-1.8,4.1":"M0,0 L-1.5,3.3");
                layers.Add(new(stroke,tint,motion==null?3.15:heavy?2.65:fine?2.15:2.4,slide,x));
                motion?.Cycle(slide,TranslateTransform.XProperty,1.15,-3.1,period,offset,false);
                motion?.Cycle(slide,TranslateTransform.YProperty,24.4,34.2,period,offset,false);
            }
            motion?.Light(tint,period,offset,(0,0),(.23,1),(.56,.98),(.76,.72),(1,0));
        }
    }
}
