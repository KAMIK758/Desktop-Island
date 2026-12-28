namespace Island;

internal partial class Notch
{
    // Distances are DIPs and times are milliseconds. Each axis is sampled from
    // elapsed time, independent of monitor refresh rate and dropped frames.
    readonly struct SpringAxis
    {
        readonly double from,to,decay,peak,carry,carryMs,duration;

        public SpringAxis(double from,double to,double duration,double peakFraction,
                          double overshoot,double speed){
            this.from=from;this.to=to;this.duration=duration;
            double distance=Math.Abs(to-from);
            // Set damping from the desired *first* excursion. Clamping the
            // position instead would create a shelf at the point of rebound.
            double ratio=distance<.2?0:Math.Min(.075,overshoot/distance);
            decay=ratio>0?-Math.Log(ratio):0;
            peak=duration*peakFraction;
            // Retargeting keeps the incoming tangent for a few frames, but
            // dissipates it before it can take a thin bar outside the screen.
            carryMs=Math.Min(74,duration*.28);
            double room=speed<0?Math.Max(0,from*.20):10;
            double limit=Math.Min(Math.Min(10,room),1+distance*.24)/(.106*carryMs);
            carry=Math.Clamp(speed,-limit,limit);
        }
        public double At(double t){
            if(t<=0)return from;
            if(t>=1)return to;
            double ms=t*duration;
            double rest;
            if(decay==0){
                rest=1-Ease(t);
            }else{
                // Closed-form underdamped step. A smooth taper removes the
                // residual second ripple with zero terminal position error.
                double x=ms/peak;
                var (sin,cos)=Math.SinCos(Math.PI*x);
                rest=Math.Exp(-decay*x)*(cos+decay/Math.PI*sin);
                if(t>.70)rest*=1-Ease((t-.70)/.30);
            }
            double r=Math.Max(0,1-ms/carryMs);
            return to+(from-to)*rest+carry*ms*r*r*r;
        }
        public double Speed(double t){
            if(t>=1||duration==0)return 0;
            if(t<=0)return carry;
            double delta=Math.Min(t,.0001);
            return (At(t)-At(t-delta))/(duration*delta);
        }
    }

    // Smoothstep with zero slope at both ends. The roundness and opacity
    // never overshoot, even while the shell continues past its resting size.
    static double Ease(double t){
        t=Math.Clamp(t,0,1);
        return t*t*(3-2*t);
    }
    SpringAxis horizontal,vertical;
    int motionMs;
    double sampledPhase=1;
    void PlanMotion(Outline from,Outline next,double vx,double vy){
        double dx=Math.Abs(next.Width-from.Width),dy=Math.Abs(next.Height-from.Height);
        bool reveal=from.Visible<.99||next.Visible<.99;
        bool stretch=dy>=14&&!reveal;
        bool grow=next.Height>from.Height;
        // Opening spreads first. On dismissal the lower edge draws up
        // a little before the sides follow it in.
        motionMs=reveal?(next.Visible==0?145:195):
            stretch?(grow?342:292):dx>=18?248:190;
        double bounceX=reveal?0:Math.Min(dx*(stretch?.037:.022),4.8);
        double bounceY=stretch?(grow?Math.Min(8,dy*.058):
            Math.Min(Math.Min(4.4,next.Height*.095),dy*.049)):0;
        horizontal=new(from.Width,next.Width,motionMs,stretch?(grow?.525:.645):.59,bounceX,reveal?0:vx);
        vertical=new(from.Height,next.Height,motionMs,grow?.59:.54,bounceY,reveal?0:vy);
    }
    Outline SampleOutline(double t){
        if(t<=0)return start;
        if(t>=1)return end;
        var curve=Ease(t/(start.Visible==end.Visible?.63:1));
        return new(Math.Clamp(horizontal.At(t),2*Shoulder+1,Width),
            Math.Clamp(vertical.At(t),0,Height-CapsuleGap),
            start.Round+(end.Round-start.Round)*curve,
            start.Visible+(end.Visible-start.Visible)*curve);
    }
}
