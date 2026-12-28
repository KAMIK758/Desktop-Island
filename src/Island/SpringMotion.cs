namespace Island;

internal partial class Notch
{
    // Distances are DIPs and times are milliseconds. Each axis is sampled from
    // elapsed time, independent of monitor refresh rate and dropped frames.
    readonly struct SpringAxis
    {
        readonly double from,to,duration,turn,excursion,launch,brake,entry,spread,incoming,carry,carryMs;
        readonly bool toward;
        const double Recovery=.55;

        public SpringAxis(double from,double to,double duration,double peakFraction,
                          double overshoot,double speed){
            this.from=from;this.to=to;this.duration=duration;
            double distance=Math.Abs(to-from);
            excursion=distance<.2?0:Math.Min(.078,overshoot/distance);
            double longStroke=Ease((distance-36)/270);
            turn=excursion>0?Math.Clamp(peakFraction,.46,.76):1;
            // A smaller travel starts more briskly. On a longer stroke the
            // broad middle of the curve keeps individual frame steps small.
            // Early crests otherwise amplify acceleration by 1 / turn²,
            // especially on the short separation path of a device droplet.
            double launchLimit=1.60*turn*turn/(1+excursion);
            spread=excursion>0?9*longStroke:0;
            launch=excursion==0?.392:Math.Min(launchLimit,.634-.197*Ease((distance-24)/264)-.022*longStroke);
            double relative=turn==1?0:turn/(1-turn);
            // Match the second derivative on both sides of the turnaround.
            // There is one crest, then a monotonic, zero-acceleration landing.
            brake=Recovery*relative*relative*excursion/(1+excursion);

            // Feed same-direction momentum into the first Bezier handle.
            // A short decaying pulse on its own can almost stop, or even
            // reverse, in the middle of an uninterrupted outward gesture.
            incoming=speed;
            toward=(to-from)*speed>0;
            entry=0;
            if(toward&&distance>.2&&duration>0){
                double tangent=(to-from)*(1+excursion)*5/(turn*duration);
                entry=Math.Min(.55,speed/tangent);
                speed-=entry*tangent;
                launch=Math.Min(1-brake,launch+.85*entry);
            }
            // For a reversal, dissipate the incoming velocity over a small
            // amount of free space, then hand it back over the whole stroke.
            // Integral of (1-u)^2(1+.75u) from 0 to 1 = 19/48.
            double room=Math.Min(14.75,1.4+distance*.25);
            if(speed<0)room=Math.Min(room,Math.Max(.015,from*.21));
            if(toward)room=Math.Min(room,distance*.45);
            carry=Math.Abs(speed)<1e-8?0:speed;
            carryMs=Math.Min(Math.Min(85,duration*.33),room*(48d/19)/Math.Max(.001,Math.Abs(carry)));
        }

        // A degree-seven correction spreads the peak of a long stroke.
        // Its value, velocity and acceleration are zero at both ends, so
        // the initial response and the curvature of the crest stay intact.
        static double Arc(double t,double a,double b,double entry=0,double spread=0){
            double u=1-t;
            return 5*entry*t*u*u*u*u+t*t*(10*a*u*u*u+t*(10*(1-b)*u*u+t*(5*u+t)))
                -spread*t*t*t*t*u*u*u;
        }
        static double Rate(double t,double a,double b,double entry=0,double spread=0){
            double u=1-t;
            return 5*entry*u*u*u*(1-5*t)+5*u*t*(4*a*u*u+6*(1-b-a)*u*t+4*b*t*t)
                -spread*t*t*t*u*u*(4-7*t);
        }
        double Position(double t)=>t<=turn?(1+excursion)*Arc(t/turn,launch,brake,entry,spread):
            1+excursion*(1-Arc((t-turn)/(1-turn),Recovery,0));
        double Offset(double u)=>carry*carryMs*u*(1-u*(.625+u*(1d/6-u*.1875)));

        public double At(double t){
            if(t<=0)return from;
            if(t>=1||duration<=0)return to;
            double p=Position(t);
            double y=from+(to-from)*p;
            if(carry==0||!toward&&t>=turn)return y;
            double u=Math.Min(1,t*duration/carryMs);
            return y+Offset(u)*(1-(toward?p:Soften(t/turn)));
        }
        public double Speed(double t){
            if(t>=1||duration==0)return 0;
            if(t<=0)return incoming;
            double rate=t<=turn?(1+excursion)*Rate(t/turn,launch,brake,entry,spread)/turn:
                -excursion*Rate((t-turn)/(1-turn),Recovery,0)/(1-turn);
            double speed=(to-from)*rate/duration;
            if(carry==0||!toward&&t>=turn)return speed;
            double u=Math.Min(1,t*duration/carryMs);
            double offsetRate=carry*(1-u)*(1-u)*(1+.75*u);
            double part=toward?Position(t):Soften(t/turn);
            double release=toward?rate:Rate(t/turn,0,0)/turn;
            return speed+offsetRate*(1-part)-Offset(u)*release/duration;
        }
    }

    static double Soften(double t){
        t=Math.Clamp(t,0,1);
        return t*t*t*(10+t*(6*t-15));
    }

    // Smoothstep with zero slope at both ends. The roundness and opacity
    // never overshoot, even while the shell continues past its resting size.
    static double Ease(double t){
        t=Math.Clamp(t,0,1);
        return t*t*(3-2*t);
    }
    SpringAxis horizontal,vertical;
    int motionMs;
    SpringAxis visibility;
    double sampledPhase=1;
    // A flatter velocity peak needs a little more time to land. Reserve
    // it in the planner so each spring still crests exactly when requested.
    static double StrokeCrest(double from,double to,double nominal)=>
        nominal-(to<from?.029:.014)*Ease((Math.Abs(to-from)-36)/270);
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
        double openedMs=intentional?281+85*travel:preview?250+78*travel:241+74*travel;
        motionMs=reveal?(next.Visible==0?174:242):
            stretch?(int)Math.Round(grow?openedMs:236+83*travel):
            (int)Math.Round(189+71*Math.Sqrt(Math.Clamp(dx/190d,0,1)));
        double bounceX=reveal?0:Math.Min(dx*(stretch&&grow&&intentional?.047:.03),intentional?5.3:3.35);
        double bounceY=stretch?(grow?(intentional?Math.Min(7.6,dy*.071):Math.Min(3.38,dy*.041)):
            Math.Min(Math.Min(2.94,next.Height*.084),dy*.04)):0;
        if(reveal&&next.Visible==1)bounceY=Math.Min(2.7,dy*.034);
        // The reveal shares one clock with the contour. Express opacity in
        // percentage points to give the spring the same precision and room
        // to brake as a short physical stroke. Never overshoot 0 or 1.
        visibility=new(from.Visible*100,next.Visible*100,motionMs,.64,0,
            from.Visible==next.Visible?0:visibility.Speed(sampledPhase));
        horizontal=new(from.Width,next.Width,motionMs,StrokeCrest(from.Width,next.Width,stretch?(grow?.553:.678):.612),bounceX,vx);
        vertical=new(from.Height,next.Height,motionMs,StrokeCrest(from.Height,next.Height,grow?(intentional?.605:.635):.644),bounceY,vy);
    }
    Outline SampleOutline(double t){
        if(t<=0)return start;
        if(t>=1)return end;
        var curve=Soften(t/(start.Visible==end.Visible?.655:1));
        return new(Math.Clamp(horizontal.At(t),2*Shoulder+1,HostWidth),
            Math.Clamp(vertical.At(t),0,capacity-CapsuleGap),
            start.Round+(end.Round-start.Round)*curve,
            start.Visible==end.Visible?end.Visible:Math.Clamp(visibility.At(t)*.01,0,1));
    }
}
