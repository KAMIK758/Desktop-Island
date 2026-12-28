namespace Island;

internal partial class Notch
{
    // Distances are DIPs and times are milliseconds. Each axis is sampled from
    // elapsed time, independent of monitor refresh rate and dropped frames.
    readonly struct SpringAxis
    {
        readonly double from,to,decay,peak,carry,carryMs,duration,ratio,blend;

        public SpringAxis(double from,double to,double duration,double peakFraction,
                          double overshoot,double speed){
            this.from=from;this.to=to;this.duration=duration;
            double distance=Math.Abs(to-from);
            // Set damping from the desired *first* excursion. Clamping the
            // position instead would create a shelf at the point of rebound.
            ratio=distance<.2?0:Math.Min(.078,overshoot/distance);
            blend=.28+.41*Ease((distance-45)/218);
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
                // Ease into the first few frames without delaying the peak.
                // The time correction and its first two derivatives vanish
                // at the turn. Carry remains in real time on a reversal.
                if(x<1){
                    double left=1-x;
                    x*=1-.225*left*left*left;
                }
                var (sin,cos)=Math.SinCos(Math.PI*x);
                rest=Math.Exp(-decay*x)*(cos+decay/Math.PI*sin);
                // Long collapses otherwise cross most of the screen in just
                // a handful of frames. Spread travel across the first arc,
                // preserving its endpoint and zero tangent at the single apex.
                if(x<1)rest+=(1-(1+ratio)*Ease(x)-rest)*blend;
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
        // A short hover and a full panel should feel connected, with the
        // same fast take-off and more settling time for a longer journey.
        double travel=Math.Sqrt(Math.Clamp(dy/260d,0,1));
        bool preview=shape==Shape.Peek;
        bool intentional=shape==Shape.Panel&&!receivingDrop;
        double openedMs=intentional?293+79*travel:preview?263+76*travel:245+68*travel;
        motionMs=reveal?(next.Visible==0?155:218):
            stretch?(int)Math.Round(grow?openedMs:241+74*travel):
            (int)Math.Round(182+73*Math.Sqrt(Math.Clamp(dx/190d,0,1)));
        double bounceX=reveal?0:Math.Min(dx*(stretch&&grow&&intentional?.045:.026),intentional?5.1:3.2);
        double bounceY=stretch?(grow?(intentional?Math.Min(7.9,dy*.067):Math.Min(3.2,dy*.038)):
            Math.Min(Math.Min(2.8,next.Height*.082),dy*.04)):0;
        if(reveal&&next.Visible==1)bounceY=Math.Min(2.7,dy*.034);
        horizontal=new(from.Width,next.Width,motionMs,stretch?(grow?.548:.653):.585,bounceX,vx);
        vertical=new(from.Height,next.Height,motionMs,grow?(intentional?.613:.636):.619,bounceY,vy);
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
