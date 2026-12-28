using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Linq;
using System.Collections.Generic;

static partial class Integration
{
    static async Task PulseProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        bool animate=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        if(!animate){
            stage("work",true,true);
            Yes(peers.All(n=>Get(n,"breathingLogo")==null),"no pulse when system effects are disabled");
            return;
        }
        object Agent(string status)=>Activator.CreateInstance(a.GetType("Island.CodexState")!,true,
            "5 小时剩余 81%","",status,new[]{"调整边距"},true)!;
        int turns=0,misplaced=0,still=0,markers=0,recognised=0;
        double dullest=1,brightest=0,small=2,large=0,drift=0,reset=0,leap=0,first=0,crest=0;
        foreach(bool pill in new[]{true,false}){
            stage("work",pill,true);
            await Task.Delay(311);
            for(int k=0;k<66;k++){
                await Task.Delay(49);
                foreach(var n in peers){
                    var mark=(Image)Get(n,"breathingLogo");
                    var button=DescendantButtons((FrameworkElement)Get(n,"page")).Single(b=>AutomationProperties.GetName(b)=="打开 ChatGPT");
                    double alpha=mark.Opacity,scale=mark.RenderTransform.Value.M11;
                    small=Math.Min(small,scale);large=Math.Max(large,scale);
                    dullest=Math.Min(dullest,alpha);brightest=Math.Max(brightest,alpha);
                    drift=Math.Max(drift,Math.Abs(alpha-((Image)Get(main,"breathingLogo")).Opacity));
                    if(!button.RenderTransform.Value.IsIdentity)misplaced++;
                    if(k%5==3){
                        Call(n,"Draw",true,false);n.UpdateLayout();
                        var fresh=(Image)Get(n,"breathingLogo");
                        reset=Math.Max(reset,Math.Abs(fresh.Opacity-alpha));
                        leap=Math.Max(leap,Math.Abs(fresh.RenderTransform.Value.M11-scale));
                        turns++;
                    }
                }
            }
            foreach(var n in peers){
                Call(n,"Agent",Agent("等待你操作"));n.UpdateLayout();
                var dot=(Border)Get(n,"WaitingMarker");
                if(Get(n,"breathingLogo")!=null||!dot.IsVisible)still++;
                first=Math.Max(first,dot.RenderTransform.Value.M11);
            }
            for(int k=0;k<18;k++){
                await Task.Delay(20);
                foreach(var n in peers){
                    var dot=(Border)Get(n,"WaitingMarker");
                    crest=Math.Max(crest,dot.RenderTransform.Value.M11);
                    if(k==16&&Math.Abs(dot.RenderTransform.Value.M11-1)<.001&&dot.Opacity>.999)markers++;
                }
            }
            foreach(var n in peers){
                Call(n,"Agent",Agent("正在执行"));n.UpdateLayout();
                set(n,"opened",true);set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Home"));
                Call(n,"Draw",false,false);n.UpdateLayout();
            }
            await Task.Delay(355);
            var widths=new HashSet<double>();
            for(int j=0;j<30;j++){
                await Task.Delay(48);
                foreach(var n in peers){
                    var arc=Nodes((FrameworkElement)Get(n,"page")).OfType<System.Windows.Shapes.Path>()
                        .FirstOrDefault(p=>p.Width==16&&p.RenderTransform is RotateTransform);
                    if(arc!=null){widths.Add(Math.Round(arc.StrokeDashOffset,2));recognised++;}
                }
            }
            if(animate&&widths.Count<12)still++;
        }
        Log(FormattableString.Invariant($"PULSE redraws={turns} luminance={dullest:F3}..{brightest:F3} scale={small:F3}..{large:F3} reset={reset:F3} sizeStep={leap:F3} delta={drift:F3} badTargets={misplaced} still={still} first={first:F2} crest={crest:F3} markers={markers} arcs={recognised}"));
        Yes(!animate||turns>=22&&dullest>=.67&&brightest<=1&&brightest-dullest>.16&&small>=.95&&large<=1.05&&large-small>.023,"working mark has restrained amplitude");
        Yes(!animate||drift<.04&&reset<.04&&leap<.008&&misplaced==0,"synchronized breathing carries across redraws without shifting the button");
        Yes(!animate||markers>=2&&first<.91&&crest>1.018&&crest<1.19&&still==0&&recognised>=58,"waiting marker settles and the progress arc moves");
    }
}
