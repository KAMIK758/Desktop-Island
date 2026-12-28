using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

// A fixed, inset path is redrawn only when its geometry changes. Each pen advances
// along this same contour. No screenshot, layout timer or per-frame path building.
internal sealed class UnreadLight : FrameworkElement
{
    readonly MatrixTransform focalPoint=new();
    AnimationClock? sweepClock;
    double launchDistance;
    bool launchReverse;
    double colorAge;
    (double Width,double Height,double Shoulder,double Inset,bool Capsule) sweepShape;
    GradientStopCollection? liveBand;
    (double Offset,Color Color)[]? previousBand;
    internal ScaleTransform ContourScale {get;}=new();
    bool capsule,animate;
    long pulseId;
    static Color Hue(LightKind kind)=>kind switch {
        LightKind.Codex=>Color.FromRgb(164,135,255),
        LightKind.Waiting=>Color.FromRgb(255,137,42),
        LightKind.Completed=>Color.FromRgb(87,195,255),
        LightKind.Timer=>Color.FromRgb(255,94,89),
        LightKind.Wellness=>Color.FromRgb(255,208,72),
        _=>Color.FromRgb(64,228,192)
    };
    public Color HueColor=>Hue(Kind);
    const int BlendMs=250;
    Color blendFrom;
    long blendedAt;
    public bool Blending=>blendedAt!=0&&Environment.TickCount64-blendedAt<BlendMs;
    Color VisibleTint(){
        if(!Blending)return HueColor;
        double t=Math.Clamp((Environment.TickCount64-blendedAt)/(double)BlendMs,0,1);
        t=t*t*(3-2*t);
        byte Lerp(byte from,byte to)=>(byte)Math.Round(from+(to-from)*t);
        var end=HueColor;
        return Color.FromRgb(Lerp(blendFrom.R,end.R),Lerp(blendFrom.G,end.G),Lerp(blendFrom.B,end.B));
    }
    void Blend(Animatable brush,DependencyProperty key,Color to){
        if(!Blending)return;
        var dest=HueColor;
        byte Shift(int value,int oldTone,int tone)=>(byte)Math.Clamp(value+oldTone-tone,0,255);
        var from=Color.FromArgb(to.A,Shift(to.R,blendFrom.R,dest.R),Shift(to.G,blendFrom.G,dest.G),Shift(to.B,blendFrom.B,dest.B));
        if(brush is GradientStop item&&previousBand is {Length:>1} old){
            int index=Array.FindIndex(old,k=>k.Offset>=item.Offset);
            if(index>0){
                var left=old[index-1];var right=old[index];
                double f=(item.Offset-left.Offset)/(right.Offset-left.Offset);
                byte Mix(byte a,byte b)=>(byte)Math.Round(a+(b-a)*f);
                from=Color.FromArgb(to.A,Mix(left.Color.R,right.Color.R),Mix(left.Color.G,right.Color.G),Mix(left.Color.B,right.Color.B));
            }else from=Color.FromArgb(to.A,old[0].Color.R,old[0].Color.G,old[0].Color.B);
        }
        // Seed the brush with the previous *visible* colour before WPF's
        // first tick. A layout in the middle of the same change resumes
        // from the elapsed fraction, without replaying the old hue.
        var color=new ColorAnimation(from,to,TimeSpan.FromMilliseconds(BlendMs)){
            FillBehavior=FillBehavior.Stop,
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
        Notch.BeginCue(brush,key,color,colorAge);
    }
    Pen Solid(Color color,double width){
        var ink=new SolidColorBrush(color);
        Blend(ink,SolidColorBrush.ColorProperty,color);
        var pen=new Pen(ink,width);
        if(pen.CanFreeze)pen.Freeze();
        return pen;
    }
    internal static DoubleAnimationUsingKeyFrames Pulses(){
        var frames=new DoubleAnimationUsingKeyFrames{Duration=TimeSpan.FromMilliseconds(Logic.CompletionMs),FillBehavior=FillBehavior.Stop};
        void Key(int ms,double alpha)=>frames.KeyFrames.Add(new SplineDoubleKeyFrame(alpha,
            KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(ms)),new KeySpline(.35,0,.30,1)));
        Key(0,0);
        for(int pulse=0;pulse<2;pulse++){
            // Two long, soft crests with a dark pause, contained in the 4 s card.
            int start=120+pulse*1760;
            Key(start,0);Key(start+250,1);Key(start+950,1);Key(start+1530,0);
        }
        Key(Logic.CompletionMs,0);
        return frames;
    }
    int level;
    double shoulder;
    public LightKind Kind {get;private set;}
    public bool ClosedTrack=>capsule;
    public bool Moving=>focalPoint.HasAnimatedProperties;
    public Point SamplePoint=>new(focalPoint.Matrix.OffsetX,focalPoint.Matrix.OffsetY);
    public double PathLength {get;private set;}
    public double CoreWidth {get;private set;}
    public double SweepSeconds {get;private set;}
    public int Brightness=>level;
    public UnreadLight(){
        IsHitTestVisible=false;
        Focusable=false;
        Visibility=Visibility.Collapsed;
        Unloaded+=(_,_)=>Stop();
    }
    protected override AutomationPeer OnCreateAutomationPeer()=>new FrameworkElementAutomationPeer(this);
    public void Stop(){
        sweepClock=null;
        liveBand=null;
        if(focalPoint.HasAnimatedProperties)focalPoint.BeginAnimation(MatrixTransform.MatrixProperty,null);
    }
    public void Configure(LightKind kind,bool round,int intensity,bool moving,double inset,bool transition,long eventId=0,bool reply=false,long end=0){
        bool wasOff=Kind==LightKind.Off||Visibility!=Visibility.Visible;
        bool wasDone=Kind==LightKind.Completed;
        bool motionChanged=animate!=moving;
        bool colorChanged=Kind!=kind||pulseId!=eventId;
        if(!moving||kind==LightKind.Off||Kind==LightKind.Off){blendedAt=0;previousBand=null;}
        else if(Kind!=kind){
            previousBand=liveBand?.Select(s=>(s.Offset,s.Color)).ToArray();
            blendFrom=VisibleTint();
            blendedAt=Environment.TickCount64;
        }
        pulseId=eventId;
        Kind=kind;
        if(kind==LightKind.Off){
            if(Visibility!=Visibility.Collapsed){
                Stop();BeginAnimation(OpacityProperty,null);
                Visibility=Visibility.Collapsed;
            }
            return;
        }
        intensity=Math.Clamp(intensity,0,2);
        bool changed=colorChanged||Visibility!=Visibility.Visible||capsule!=round||level!=intensity||animate!=moving||shoulder!=inset;
        capsule=round;level=intensity;animate=moving;shoulder=inset;
        if(changed){
            var name=kind switch{
                LightKind.Codex=>"Codex 工作中",LightKind.Waiting=>"Codex 等待你操作",
                LightKind.Completed=>reply?"Codex 已回复":"Codex 任务完成",LightKind.Timer=>"倒计时结束",
                LightKind.Wellness=>"日常提醒",_=>"消息提醒"
            };
            AutomationProperties.SetName(this,(capsule?"胶囊跑马灯 · ":"瀑布跑马灯 · ")+name);
            Visibility=Visibility.Visible;
            InvalidateVisual();
        }
        if(kind==LightKind.Completed){
            // WPF applies new animation clocks on its next tick. Keep the
            // underlying value dark both before the first tick and after flash 2.
            if(colorChanged||motionChanged||!animate){
                BeginAnimation(OpacityProperty,null);
                Opacity=animate?0:1;
                if(animate){
                    // A brief interruption can reveal the same card again.
                    // Resume its original timeline instead of flashing twice more.
                    var pulses=Pulses();
                    var elapsed=end==0?0:Math.Clamp(Environment.TickCount64-end+Logic.CompletionMs,0,Logic.CompletionMs);
                    Notch.BeginCue(this,OpacityProperty,pulses,elapsed);
                }
            }
            return;
        }
        // A level change, route change or rounded corner is not a new
        // notification. Keep a running light at its current intensity.
        if(!animate){
            Opacity=1;
            BeginAnimation(OpacityProperty,null);
        }else if(wasOff||wasDone){
            double from=wasDone?Opacity:0;
            Opacity=1;
            DoubleAnimationBase appear;
            if(transition&&wasOff){
                var frames=new DoubleAnimationUsingKeyFrames{FillBehavior=FillBehavior.Stop};
                frames.KeyFrames.Add(new DiscreteDoubleKeyFrame(0,TimeSpan.Zero));
                frames.KeyFrames.Add(new LinearDoubleKeyFrame(0,TimeSpan.FromMilliseconds(105)));
                frames.KeyFrames.Add(new SplineDoubleKeyFrame(1,TimeSpan.FromMilliseconds(240),new KeySpline(.33,0,.39,1)));
                appear=frames;
            }else appear=new DoubleAnimation(from,1,TimeSpan.FromMilliseconds(146)){
                EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut}};
            appear.FillBehavior=FillBehavior.Stop;
            Notch.BeginCue(this,OpacityProperty,appear);
        }
    }
    static PathGeometry Track(double w,double h,double shoulder,double inset,bool closed){
        var profile=new Contour(h,shoulder);
        double left=shoulder+inset,right=w-left,top=closed?inset:0,bottom=h-inset;
        double radius=Math.Clamp(profile.Radius-inset,0,(right-left)/2);
        double flare=closed?radius:profile.Flare;
        double tip=closed?left+radius:Math.Max(inset,left-flare);
        double tangent=closed?top+radius:Math.Min(bottom-radius,top+flare);
        // Start at the left shoulder. The waterfall has no stroke across the screen edge.
        var path=new PathFigure{StartPoint=new Point(tip,top),IsFilled=true,IsClosed=closed};
        Point previous=path.StartPoint;
        void Line(double x,double y){
            previous=new Point(x,y);
            path.Segments.Add(new LineSegment(previous,true));
        }
        void Curve(double cx,double cy,double x,double y){
            var end=new Point(x,y);
            profile.Bend(previous,new Point(cx,cy),end).Append(path);
            previous=end;
        }
        Curve(left,top,left,tangent);
        Line(left,bottom-radius);
        Curve(left,bottom,left+radius,bottom);
        Line(right-radius,bottom);
        Curve(right,bottom,right,bottom-radius);
        Line(right,tangent);
        Curve(right,top,w-tip,top);
        if(closed)Line(tip,top);
        var g=new PathGeometry(new[]{path});
        g.Freeze();
        return g;
    }
    static double Length(PathGeometry geometry,Point? anchor,out double fraction){
        fraction=0;
        if(geometry.Figures.Count==0)return 0;
        var figure=geometry.Figures[0];
        double length=0;
        Point last=figure.StartPoint;
        double nearest=double.MaxValue,at=0;
        void Add(Point p){
            var side=p-last;
            double line=side.Length;
            if(anchor is {} q&&line>.0001){
                double t=Math.Clamp(Vector.Multiply(q-last,side)/(line*line),0,1);
                double miss=(q-(last+t*side)).LengthSquared;
                if(miss<nearest){at=length+t*line;nearest=miss;}
            }
            length+=line;last=p;
        }
        foreach(var part in figure.Segments){
            if(part is LineSegment line)Add(line.Point);
            else if(part is BezierSegment q){
                // WPF can discard unfilled open paths when flattening for a fill.
                // Measure this stroke directly, only on a size or shape change.
                Point start=last;
                for(int i=1;i<=16;i++){
                    double u=i/16d,v=1-u;
                    Add(start+(q.Point1-start)*(3*u*v*v)+(q.Point2-start)*(3*u*u*v)+(q.Point3-start)*(u*u*u));
                }
            }
        }
        if(figure.IsClosed)Add(figure.StartPoint);
        if(anchor!=null&&length>0)fraction=at/length;
        return length;
    }
    // Map distance back to clock time when a changing outline creates a
    // new path. Otherwise repeated relayouts at a tip can stall the light.
    const double TipTime=.087;
    static double ClockFraction(double distance){
        double part=Math.Min(distance,1-distance),q=TipTime;
        double t=part<q/(2*(1-q))?Math.Sqrt(Math.Max(0,2*q*(1-q)*part)):part*(1-q)+q*.5;
        return distance>.5?1-t:t;
    }

    protected override void OnRender(DrawingContext dc){
        // Preserve progress on the perimeter across shape changes. A redraw
        // must not teleport an active light to the start of its new path.
        // Several DPI or layout updates can arrive before the first clock
        // tick. Retain the launch position including the waterfall return.
        double progress=sweepClock==null?0:sweepClock.CurrentProgress??launchDistance;
        bool reverse=sweepClock!=null&&(sweepClock.CurrentGlobalSpeed is {} speed?speed<0:launchReverse);
        colorAge=Blending?Math.Clamp(Environment.TickCount64-blendedAt,0,BlendMs):0;
        double w=ActualWidth,h=ActualHeight;
        if(Visibility!=Visibility.Visible||h<3||w<2*shoulder+12){Stop();return;}
        bool slim=h<10;
        CoreWidth=level switch{0=>1.65,2=>2.85,_=>2.25};
        if(Kind==LightKind.Completed)CoreWidth+=level==0?.45:.8;
        if(slim)CoreWidth=Math.Min(h*.36,CoreWidth*.76);
        double inset=Math.Min(h*.27,CoreWidth*.5+.65);
        var geometry=(w,h,shoulder,inset,capsule);
        // A palette change leaves the active sweep clock untouched, including
        // the return leg of the open waterfall path.
        // A closed track also contains the top ledge. At a shape change
        // its distance fraction means something entirely different. Project
        // the old point onto the new path during the existing length pass.
        Point? anchor=null;
        if(sweepClock!=null&&sweepShape.Capsule!=capsule&&sweepShape.Height>0&&sweepShape.Width>0){
            var point=SamplePoint;
            anchor=new Point(w*.5+(point.X-sweepShape.Width*.5)*(w-2*shoulder)/
                Math.Max(1,sweepShape.Width-2*sweepShape.Shoulder),point.Y*h/sweepShape.Height);
        }
        if(!animate||Kind==LightKind.Completed||sweepShape!=geometry)Stop();
        sweepShape=geometry;
        var path=Track(w,h,shoulder,inset,capsule);
        double length=PathLength=Length(path,anchor,out var projection);
        if(anchor!=null)progress=projection;
        if(length<8)return;
        // Transform the path and the moving glow, never the pen thickness.
        // The clock uses its own immutable path so a spring does not restart it.
        ContourScale.CenterX=w*.5;
        var stroke=path.Clone();
        stroke.Transform=ContourScale;
        var spot=new TransformGroup();
        spot.Children.Add(focalPoint);spot.Children.Add(ContourScale);
        double strength=level switch{0=>.58,2=>1.35,_=>1};
        if(Kind==LightKind.Completed){
            // An exact pair of soft pulses around the full outline, no moving sweep.
            var sky=HueColor;
            void Glow(double width,double opacity){
                var pen=Solid(Color.FromArgb((byte)Math.Min(255,opacity*strength),sky.R,sky.G,sky.B),width);
                dc.DrawGeometry(null,pen,stroke);
            }
            if(!slim){
                Glow(CoreWidth+11,23);
                Glow(CoreWidth+4,73);
            }
            Glow(CoreWidth,255);
            if(!slim)dc.DrawGeometry(null,Solid(Color.FromArgb((byte)(94*strength),197,236,255),CoreWidth*.45),stroke);
            return;
        }
        // A single moving transform drives the core and two feathered halos. A
        // narrow transverse radius prevents a second streak on the opposite edge.
        double reach=slim?19:Math.Clamp(length*(capsule?.17:.27),36,level==2?92:74);
        double across=slim?Math.Max(1.6,h*.57):Math.Min(32,h*.68);
        double seconds=capsule?Math.Clamp(length/128,3,7.2):Math.Clamp(length/120,1.85,4.2);
        if(slim)seconds=capsule?2.8:1.55;
        SweepSeconds=seconds;
        if(animate&&sweepClock==null){
            // Match the initial frame of the replacement clock even before
            // WPF delivers its first tick on a resized contour.
            launchDistance=progress;launchReverse=!capsule&&reverse;
            path.GetPointAtFractionLength(progress,out var start,out var tangent);
            focalPoint.Matrix=new Matrix(tangent.X,tangent.Y,-tangent.Y,tangent.X,start.X,start.Y);
            if(!capsule){
                progress=ClockFraction(progress);
                if(reverse)progress=2-progress;
            }
            var slide=new MatrixAnimationUsingPath{
                PathGeometry=path,DoesRotateWithTangent=true,
                AccelerationRatio=capsule?0:TipTime,DecelerationRatio=capsule?0:TipTime,
                BeginTime=TimeSpan.FromSeconds(-progress*seconds),
                Duration=TimeSpan.FromSeconds(seconds),AutoReverse=!capsule,
                RepeatBehavior=RepeatBehavior.Forever
            };
            sweepClock=slide.CreateClock();
            focalPoint.ApplyAnimationClock(MatrixTransform.MatrixProperty,sweepClock);
        }else if(!animate){
            focalPoint.Matrix=new Matrix(1,0,0,1,w*.5,h-inset);
        }
        Color Tint(double alpha,int r,int g,int b)=>Color.FromArgb((byte)Math.Clamp(Math.Round(alpha*strength),0,255),
            (byte)r,(byte)g,(byte)b);
        bool coding=Kind==LightKind.Codex;
        var color=HueColor;
        var outline=Solid(Tint(slim?38:45,color.R,color.G,color.B),slim?.9:1.1);
        dc.DrawGeometry(null,outline,stroke);
        void Band(double width,double power,double radius){
            var stops=coding?new GradientStopCollection {
                new(Tint(245*power,233,219,255),0),new(Tint(225*power,194,157,255),.20),
                new(Tint(185*power,151,105,255),.42),new(Tint(112*power,116,105,249),.64),
                new(Tint(41*power,86,126,252),.83),new(Tint(0,77,143,248),1)
            }:Kind==LightKind.Notification?new GradientStopCollection {
                new(Tint(245*power,174,255,237),0),new(Tint(225*power,90,246,214),.20),
                new(Tint(185*power,46,220,212),.42),new(Tint(112*power,48,198,227),.64),
                new(Tint(41*power,77,174,237),.83),new(Tint(0,80,160,250),1)
            }:new GradientStopCollection{
                new(Tint(248*power,255,(255+color.G)/2,(255+color.B)/2),0),
                new(Tint(240*power,255,color.G,color.B),.23),
                new(Tint(185*power,255,color.G,color.B),.46),
                new(Tint(95*power,253,color.G*9/10,color.B),.68),
                new(Tint(0,255,color.G,color.B),1)
            };
            if(Blending){
                foreach(var stop in stops)Blend(stop,GradientStop.ColorProperty,stop.Color);
            }else stops.Freeze();
            if(power==1)liveBand=stops;
            // Tangent space travels with the focal point. A closed loop has
            // a longer wake; on an open contour both ends can lead.
            double wake=capsule&&animate&&!slim?reach*radius*.264:0;
            var paint=new RadialGradientBrush(stops){MappingMode=BrushMappingMode.Absolute,
                Center=new(-wake,0),GradientOrigin=new(0,0),RadiusX=reach*radius,RadiusY=across,
                Transform=spot};
            var pen=new Pen(paint,width){LineJoin=PenLineJoin.Round,StartLineCap=PenLineCap.Round,EndLineCap=PenLineCap.Round};
            dc.DrawGeometry(null,pen,stroke);
        }
        if(!slim){
            Band(CoreWidth+7,.084,1.16);
            Band(CoreWidth+2.8,.21,1.05);
        }
        Band(CoreWidth,1,1);
        if(!slim)Band(CoreWidth*.47,.72,.285);
    }
}
