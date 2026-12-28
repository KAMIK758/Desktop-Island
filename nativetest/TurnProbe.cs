using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Collections.Generic;

static partial class Integration
{
    static void TurnProbe(Window main){
        var type=Get(main,"horizontal").GetType();
        var at=type.GetMethod("At",Access)!;
        var speed=type.GetMethod("Speed",Access)!;
        var crestFor=main.GetType().GetMethod("StrokeCrest",Access|BindingFlags.Static)?
            .CreateDelegate<Func<double,double,double,double>>();
        (Func<double,double> pos,Func<double,double> vel) Axis(double from,double to,double duration,double crest,double extra,double v){
            crest=crestFor?.Invoke(from,to,crest)??crest;
            var obj=Activator.CreateInstance(type,from,to,duration,crest,extra,v)!;
            return (at.CreateDelegate<Func<double,double>>(obj),speed.CreateDelegate<Func<double,double>>(obj));
        }
        var steps=new List<double>();var drift=new List<double>();var slams=new List<double>();
        int curves=0,samples=0,bad=0,ends=0,jumps=0,backs=0,turns=0,longJump=0;
        double maxDrift=0,maxOver=0,error=0;
        // Full, preview and narrow views. Include an interruption during
        // launch, mid-stroke and after the first arrival on either axis.
        foreach(double origin in new[]{7d,36,68,144,274,392,482}){
            foreach(double target in new[]{36d,160,232,388,482}){
                if(Math.Abs(origin-target)<3)continue;
                double time=target>origin?366:319;
                double turn=target>origin?.605:.644;
                double extra=Math.Min(Math.Abs(target-origin)*.05,target>origin?7.6:2.94);
                var first=Axis(origin,target,time,turn,extra,0);
                var readings=Enumerable.Range(0,(int)time+1).Select(i=>first.pos(i/time)).ToArray();
                var v=Enumerable.Range(0,(int)time+1).Select(i=>first.vel(i/time)).ToArray();
                var top=v.Max(Math.Abs);
                var tenth=Array.FindIndex(readings,p=>(p-origin)/(target-origin)>=.10);
                var almost=Array.FindIndex(readings,p=>(p-origin)/(target-origin)>=.90);
                if(Math.Abs(target-origin)>320){
                    steps.Add(top);
                    Log(FormattableString.Invariant($"TRAVEL from={origin} to={target} at10={tenth} at90={almost} speed={top:F3}"));
                    if(top>3.65||almost>time*.47||tenth>time*.118)longJump++;
                }
                foreach(double stamp in new[]{3d,9,16,30,47,65,84,98,120,145,176,205,237,281,305}){
                    double p=stamp/time;double x=first.pos(p),inlet=first.vel(p);
                    foreach(double goal in new[]{origin,36,87,192,298,404,482}.Distinct()){
                        double delta=goal-x,d=Math.Abs(delta);
                        if(d<.4||Math.Abs(inlet)<.0005)continue;
                        double length=goal>x?346:318;
                        double cusp=goal>x?.605:.644;
                        double overshoot=Math.Min(d*.04,delta>0?6.75:2.9);
                        var next=Axis(x,goal,length,cusp,overshoot,inlet);
                        if(Math.Abs(next.pos(0)-x)>1e-6||Math.Abs(next.vel(0)-inlet)>1e-6)jumps++;
                        if(Math.Abs(next.pos(1)-goal)>1e-6||next.vel(1)!=0)ends++;
                        double last=inlet,maxAway=0,slowdown=0;
                        bool ahead=delta*inlet>0,seen=ahead,arrived=false,rebound=false;
                        for(int i=1;i<length;i++){
                            double k=i/length;
                            double position=next.pos(k),rate=next.vel(k);
                            double fd=(next.pos(k+.000001)-next.pos(k-.000001))/(length*.000002);
                            error=Math.Max(error,Math.Abs(rate-fd));
                            if(!double.IsFinite(position)||!double.IsFinite(rate))bad++;
                            maxAway=Math.Max(maxAway,(x-position)*Math.Sign(delta));
                            maxOver=Math.Max(maxOver,(position-goal)*Math.Sign(delta));
                            if(i<72)slowdown=Math.Max(slowdown,Math.Abs(rate-last));
                            last=rate;
                            // A shorter or longer spring can crest at a different
                            // time. Identify the first arrival geometrically.
                            var gap=(goal-position)*Math.Sign(delta);
                            double sign=rate*Math.Sign(delta);
                            if(gap<=0)arrived=true;
                            if(!arrived){
                                if(sign<-.0001&&seen){if(ahead)backs++;else turns++;seen=false;}
                                if(sign>.0001)seen=true;
                            }else{
                                if(gap>.0001)bad++;
                                if(rebound&&sign>.0001)bad++;
                                if(sign<-.0001)rebound=true;
                            }
                            samples++;
                        }
                        maxDrift=Math.Max(maxDrift,maxAway);
                        if(!ahead&&Math.Abs(inlet)>1.35&&d>=75){slams.Add(slowdown);drift.Add(maxAway);}
                        curves++;
                    }
                }
            }
        }
        static double Q(List<double> v,double q)=>v.Order().ElementAt((int)Math.Round((v.Count-1)*q));
        Log(FormattableString.Invariant($"TURNS curves={curves} samples={samples} discontinuity={jumps} endings={ends} derivative={error:F6} invalid={bad} falseReverse={backs} extraReverse={turns} fast={longJump} crest={maxOver:F3} maxDrift={maxDrift:F3}"));
        Log(FormattableString.Invariant($"FORCE {slams.Count} acceleration95={Q(slams,.95):F4} acceleration99={Q(slams,.99):F4} peakSpeed={steps.Max():F4} coast95={Q(drift,.95):F3}"));
        Yes(jumps==0&&ends==0&&error<.001&&bad==0,"every interrupted trajectory keeps position, speed and correct destination");
        Yes(maxDrift<=18.1&&maxOver<7,"turning space and arrival overshoot remain bounded");
        Yes(backs==0&&turns==0,"no false brake and no second change of direction before arrival");
        Yes(longJump==0&&Q(slams,.95)<.43,"bounded speed and launch time on long strokes");
    }
}
