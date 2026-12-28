using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    static readonly int[] waveHeights=[8,14,18,13,8],wavePeriods=[1650,1330,1810,1420,1590];
    StackPanel? wavePanel;
    bool previousPlayback,playbackChanged,carryWave;
    readonly double[] heldWave=new double[5];

    void CapturePlayback(bool motion){
        carryWave=Animate&&wavePanel!=null&&media!=null;
        playbackChanged=carryWave&&motion&&previousPlayback!=media!.Playing;
        if(carryWave&&wavePanel is {} panel){
            for(int i=0;i<5;i++){
                var bar=(Border)panel.Children[i];
                heldWave[i]=bar.Height*bar.RenderTransform.Value.M22;
            }
        }
        wavePanel=null;
    }

    // The five beats are synthetic. Blend a quiet shared pulse with each
    // stroke's own period. Position, slope and curvature meet at every peak.
    static double BeatAt(double t){
        if(t<.16)return Soften(t/.16);
        if(t<.346)return 1-.86*Soften((t-.16)/.186);
        if(t<.478)return .14+.53*Soften((t-.346)/.132);
        if(t<.632)return .67-.61*Soften((t-.478)/.154);
        if(t<.79)return .06+.81*Soften((t-.632)/.158);
        return .87*(1-Soften((t-.79)/.21));
    }

    static double StrokeAt(int i,double ms){
        int span=wavePeriods[i];
        double own=BeatAt(((ms+103*i)%span)/span);
        double group=BeatAt(((ms+55*Math.Abs(i-2))%1588)/1588);
        return 4+(waveHeights[i]-4)*(.8*own+.2*group);
    }

    sealed class WaveStroke(int index,double start,double join,double epoch):DoubleAnimationBase
    {
        protected override Freezable CreateInstanceCore()=>new WaveStroke(index,start,join,epoch);
        protected override double GetCurrentValueCore(double origin,double destination,AnimationClock clock){
            double t=clock.CurrentTime?.TotalMilliseconds??0;
            double height=StrokeAt(index,epoch+t);
            if(t<join)height=start+(height-start)*Soften(t/join);
            return height/waveHeights[index];
        }
    }

    FrameworkElement Wave(bool play=true){
        bool entering=play&&!previousPlayback;
        var p=wavePanel=Row();previousPlayback=play;
        double stamp=Stopwatch.GetTimestamp()*(1000d/Stopwatch.Frequency);
        for(int i=0;i<5;i++){
            var bar=new Border{Background=Orange,Width=2.6,Height=play?waveHeights[i]:4,CornerRadius=new(2),
                Margin=new(1.1,0,1.1,0),VerticalAlignment=VerticalAlignment.Center,RenderTransformOrigin=new(.5,.5)};
            if(play&&Animate){
                int index=i;
                double start=carryWave?heldWave[i]:StrokeAt(i,stamp);
                double join=carryWave&&entering?184+6*Math.Abs(i-2):52;
                var scale=new ScaleTransform(1,start/bar.Height);
                bar.RenderTransform=scale;
                bar.Loaded+=(_,_)=>{
                    double epoch=Stopwatch.GetTimestamp()*(1000d/Stopwatch.Frequency);
                    var beat=new WaveStroke(index,start,join,epoch){Duration=Duration.Forever};
                    scale.BeginAnimation(ScaleTransform.ScaleYProperty,beat);
                };
                bar.Unloaded+=(_,_)=>scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            }else if(!play&&carryWave&&heldWave[i]>4.001){
                var hush=new ScaleTransform(1,heldWave[i]/4);
                bar.RenderTransform=hush;
                var close=Travel(hush.ScaleY,1,179,Dissolve,0,8*Math.Abs(2-i));
                close.Completed+=(_,_)=>{hush.ScaleY=1;hush.BeginAnimation(ScaleTransform.ScaleYProperty,null);};
                hush.BeginAnimation(ScaleTransform.ScaleYProperty,close);
            }
            p.Children.Add(bar);
        }
        p.Height=20;return p;
    }
}
