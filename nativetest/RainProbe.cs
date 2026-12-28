using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Reflection;
using System.Threading.Tasks;
using System.Linq;

static partial class Integration
{
    static async Task RainProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        bool animate=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        stage("sky",true,true);Call(main,"InstallHourlyFixture");
        Border[] Tracks(Window n)=>Nodes((FrameworkElement)Get(n,"page")).OfType<Border>()
            .Where(b=>b.GetType().Name=="RainMeter").ToArray();
        foreach(var n in peers){
            set(n,"peek",true);Call(n,"Draw",false,false);n.UpdateLayout();
            Call(n,"SetHourlyHover",true);
            Yes(Tracks(n).Length==0,"no hourly meter in the read-only preview");
            set(n,"peek",false);set(n,"opened",true);set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Home"));
            Call(n,"Draw",false,false);n.UpdateLayout();
        }
        await Task.Delay(368);
        foreach(var n in peers){Call(n,"SetHourlyHover",true);n.UpdateLayout();}
        double[] target={.1,.3,.75,.45};
        int count=0,back=0,misplaced=0,intermediate=0;
        var last=new double[peers.Length,4];
        double error=0;
        for(int k=0;k<23;k++){
            await Task.Delay(20);
            for(int j=0;j<peers.Length;j++){
                var bars=Tracks(peers[j]);
                if(bars.Length!=4)throw new InvalidOperationException("Expected four precipitation meters, got "+bars.Length);
                for(int i=0;i<4;i++){
                    var strip=bars[i];
                    var child=(FrameworkElement)strip.Child;
                    var x=child.RenderTransform.Value.M11;
                    if(x<last[j,i]-.0001||x>target[i]+.001||x<0)back++;
                    if(x>.014&&x<target[i]-.01)intermediate++;
                    last[j,i]=x;
                    if(k==22)error=Math.Max(error,Math.Abs(x-target[i]));
                    if(strip.IsHitTestVisible||strip.ActualHeight<1||child.ActualWidth<45||child.ActualWidth>74)misplaced++;
                    count++;
                }
            }
        }
        var type=Tracks(main)[0].GetType();
        var empty=(Border)Activator.CreateInstance(type,new object?[]{null})!;
        var dry=(Border)Activator.CreateInstance(type,new object?[]{0})!;
        var wet=(Border)Activator.CreateInstance(type,new object?[]{100})!;
        Yes(empty.Visibility==Visibility.Hidden&&dry.Visibility==Visibility.Visible&&
            dry.Child.RenderTransform.Value.M11==0&&wet.Child.RenderTransform.Value.M11==1,"unknown, dry and certain use different encodings");
        Log(FormattableString.Invariant($"RAIN strokes={count} animated={intermediate} reversals={back} bad={misplaced} end={error:F5}"));
        Yes((!animate||intermediate>4)&&back==0&&misplaced==0&&error<.0001,"four accurate readings without blocking input or overstating a probability");
    }
}
