using System;
using System.Windows;
using System.Windows.Controls;
using System.Threading.Tasks;
using System.Linq;
using System.Reflection;
using System.Diagnostics;
using System.Windows.Media;

static partial class Integration
{
    static async Task TempoProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var windows=CurrentWindows(main);
        var kind=a.GetType("Island.MediaInfo")!;
        var rate=kind.GetProperty("PlaybackRate",Access);
        const double duration=91;
        double Playhead(Window n){
            var fill=(Border)Get(n,"progressFill");
            return duration*fill.Width*fill.RenderTransform.Value.M11/352;
        }
        void Put(Window n,double requested,double time,bool playing){
            var song=Activator.CreateInstance(kind,"模拟节目","时长校准",playing,TimeSpan.FromSeconds(time),
                TimeSpan.FromSeconds(duration),true,true,true,null)!;
            rate?.SetValue(song,requested);
            set(n,"media",song);set(n,"mediaAt",Environment.TickCount64);
        }
        int tests=0,reversed=0;
        double speedError=0,steady=0,sync=0,manual=0,first=0;
        stage("duet",true,true);
        foreach(var n in windows){
            set(n,"peek",true);
            set(n,"hoverView",Enum.Parse(n.GetType().GetNestedType("HoverView",BindingFlags.NonPublic)!,"Player"));
        }
        bool animate=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        foreach(double requested in new[]{.5,1,1.5,2,4,-1,0,17,double.NaN}){
            double rpm=requested is >0 and <=8?requested:1;
            foreach(var n in windows){
                Put(n,requested,13.75,true);Call(n,"Draw",false,false);n.UpdateLayout();
                first=Math.Max(first,Math.Abs(Playhead(n)-13.75));
            }
            await Task.Delay(113);
            var start=windows.Select(Playhead).ToArray();
            var sw=Stopwatch.StartNew();
            await Task.Delay(344);
            double elapsed=sw.Elapsed.TotalSeconds;
            for(int i=0;i<windows.Length;i++){
                var sec=Playhead(windows[i])-start[i];
                if(animate)speedError=Math.Max(speedError,Math.Abs(sec-rpm*elapsed)/rpm);
                tests++;
            }
        }
        foreach(var n in windows){
            Put(n,1,26.25,true);Call(n,"Draw",false,false);n.UpdateLayout();
        }
        await Task.Delay(145);
        if(animate)foreach(double sign in new[]{1d,-1d}){
            var displayed=windows.Select(Playhead).ToArray();
            var origin=displayed.Select(v=>v+.52*sign).ToArray();
            var sw=Stopwatch.StartNew();
            for(int i=0;i<windows.Length;i++){
                Put(windows[i],1,origin[i],true);Call(windows[i],"UpdateProgress");
                steady=Math.Max(steady,Math.Abs(displayed[i]-Playhead(windows[i])));
            }
            for(int j=0;j<46;j++){
                await Task.Delay(26);
                for(int i=0;i<windows.Length;i++){
                    if(j%14==13)Call(windows[i],"UpdateProgress");
                    var value=Playhead(windows[i]);
                    if(value+.0001<displayed[i])reversed++;
                    displayed[i]=value;
                }
            }
            for(int i=0;i<windows.Length;i++)sync=Math.Max(sync,Math.Abs(displayed[i]-origin[i]-sw.Elapsed.TotalSeconds));
        }
        foreach(var n in windows){
            Put(n,2.5,65.375,false);Call(n,"UpdateProgress");await Task.Delay(148);
            manual=Math.Max(manual,Math.Abs(Playhead(n)-65.375));
            Put(n,1,26.125,true);Call(n,"UpdateProgress");
            manual=Math.Max(manual,Math.Abs(Playhead(n)-26.125));
            set(n,"scrubbing",true);set(n,"scrubFraction",.75);Call(n,"UpdateProgress");
            manual=Math.Max(manual,Math.Abs(Playhead(n)-duration*.75));
            Call(n,"CancelScrub");
        }
        Log(FormattableString.Invariant($"TEMPO samples={tests} rateAPI={rate!=null} firstErrorSec={first:F3} normalizedSpeedError={speedError:F3} backward={reversed} clockStepSec={steady:F4} afterCorrectionSec={sync:F3} explicitSec={manual:F4}"));
        Yes(rate!=null&&tests>=9&&speedError<.1,"rendered progress follows valid source rates and falls back on invalid values");
        Yes(first<.185&&steady<.01&&sync<.125&&reversed==0,"no full-rail first frame or backward tick during small corrections");
        Yes(manual<.05,"manual seek and pause use the exact requested position");
    }
}
