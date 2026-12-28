using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;

static partial class Integration
{
    // Use the real DP callback, including the coalescing of drawing updates.
    // Make the first two clock samples artificially late without delaying
    // Windows or introducing a real busy loop.
    static async Task WaterClockProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int attempts=0,cold=0,leaked=0,teleport=0,settled=0;
        double first=0,maxAdvance=0;
        object zero=WaterMask(a,0),all=WaterMask(a,7);
        foreach(bool pill in new[]{true,false}){
            stage("calm",pill,true);
            foreach(var n in CurrentWindows(main)){
                var w=(DependencyObject)Get(n,"water");
                var property=(DependencyProperty)w.GetType().GetField("ProgressProperty",BindingFlags.Static|BindingFlags.Public)!.GetValue(null)!;
                var fire=property.GetMetadata(w).PropertyChangedCallback!;
                foreach(var mode in new[]{0,1,2,3,4}){
                    bool fromMenu=mode is 2 or 3, toMenu=mode==1;
                    object from=mode==0?zero:all,to=mode==3?zero:mode==4?WaterMask(a,2):all;
                    double length=mode switch{0=>340,1=>368,2=>324,3=>282,_=>274};
                    foreach(double behind in new[]{16d,21d,28d,35d,39d}){
                        Call(w,"Show",from,fromMenu,!fromMenu,false,false,false);
                        Call(w,"Show",to,toMenu,!toMenu,false,false,true);
                        double Tick(double ms){
                            fire(w,new DependencyPropertyChangedEventArgs(property,0d,ms/length));
                            Call(w,"PaintFrame",w,EventArgs.Empty);
                            return (double)Get(w,"progress")*length;
                        }
                        double t0=Tick(behind);
                        first=Math.Max(first,t0);
                        if(t0>8.5)cold++;
                        var time=Stopwatch.GetTimestamp();
                        double t1=Tick(behind+18);
                        double actual=Stopwatch.GetElapsedTime(time).TotalMilliseconds;
                        maxAdvance=Math.Max(maxAdvance,t1-t0-actual);
                        if(t1<t0||t1-t0-actual>4)teleport++;
                        if(Tick(length)!=length)settled++;
                        attempts++;
                    }
                }
                Call(w,"Show",all,true,false,true,true,true);
            }
            await RenderTurn(main,66);
            foreach(var n in CurrentWindows(main)){
                var w=Get(n,"water");
                Call(w,"Show",zero,false,true,false,false,true);
            }
            await RenderTurn(main,460);
            foreach(var n in CurrentWindows(main)){
                var w=Get(n,"water");
                if(!Region(w,"Near").IsEmpty||(bool)Get(w,"queued")||(double)Get(w,"progress")<1)leaked++;
            }
        }
        Log($"WATER CLOCK samples={attempts} cold={cold} first={first:F2} jump={teleport} excess={maxAdvance:F2} endpoints={settled} leaked={leaked}");
        Yes(attempts>0&&cold+teleport+leaked+settled==0,"bounded first two ticks, fixed endpoints, no hidden water render callbacks");
    }
}
