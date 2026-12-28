using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation.Peers;
using System.Windows.Media;
using System.Reflection;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Linq;

static partial class Integration
{
    static async Task ForecastProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        bool animated=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        var peers=CurrentWindows(main);
        int shifts=0,wrong=0,retained=0,opened=0,flips=0,auto=0,miss=0,painted=0,ghost=0,previews=0;
        double jump=0,anchor=0,range=0;
        var weak=new List<WeakReference>();
        var home=Enum.Parse(a.GetType("Island.View")!,"Home");
        static StackPanel Host(Window n)=>(StackPanel)Get(n,"hourlyHost");
        static FrameworkElement? Detail(Window n)=>Host(n).Children.Count<2?null:(FrameworkElement)Host(n).Children[1];
        static IEnumerable<AutomationPeer> Walk(AutomationPeer root){
            yield return root;
            var children=root.GetChildren();
            if(children!=null)foreach(var c in children)foreach(var k in Walk(c))yield return k;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Turn(Window n,bool on){
            var header=Host(n).Children[0];
            var detail=Detail(n);
            double before=detail?.Opacity??0;
            var pos=header.TranslatePoint(default,n);
            var page=(Border)Get(n,"page");
            var pageBody=page.Child;
            var play=Get(n,"wavePanel");
            Call(n,"SetHourlyHover",on);n.UpdateLayout();
            if(header!=Host(n).Children[0]||page.Child!=pageBody||play!=Get(n,"wavePanel"))shifts++;
            var after=Detail(n);
            if(detail!=null&&animated){
                jump=Math.Max(jump,Math.Abs((after?.Opacity??0)-before));
                if(after!=detail)ghost++;
            }
            if(!on&&detail!=null)weak.Add(new WeakReference(detail));
            if(!on&&after!=null&&after.IsHitTestVisible)wrong++;
            if((bool)Get(n,"hourlyOpen")!=on)wrong++;
            if(before>.9&&after!=null&&!on&&after.Opacity>.85)painted++;
            anchor=Math.Max(anchor,(pos-Host(n).Children[0].TranslatePoint(default,n)).Length);
            flips++;
        }
        [MethodImpl(MethodImplOptions.NoInlining)]
        void Check(Window n,bool entering,int elapsed){
            var window=Host(n);
            if(elapsed>300){
                var visible=Nodes(window).OfType<TextBlock>().Any(t=>t.Text=="降水概率");
                if(visible!=entering||entering!=(window.Children.Count==2))wrong++;
                if(entering){
                    opened++;
                    for(int k=0;k<4;k++){
                        var loc=window.TranslatePoint(new Point(38+k*84,window.ActualHeight-13),n);
                        var target=n.InputHitTest(loc) as DependencyObject;
                        if(target==null||target!=window&&!window.IsAncestorOf(target))miss++;
                    }
                }
            }
            if(entering&&Detail(n) is {} layer){
                range=Math.Max(range,layer.ActualHeight);
                if(elapsed>300&&layer.Opacity<.999)wrong++;
            }
            var root=UIElementAutomationPeer.CreatePeerForElement(n)!;
            int count=Walk(root).Count(p=>p.GetName()=="降水概率"&&p.GetAutomationControlType()==AutomationControlType.Text);
            if(count!=(entering?1:0))auto++;
        }
        foreach(var mode in new[]{"sky","work","duet"}){
            stage(mode,mode!="work",true);Call(main,"InstallHourlyFixture");
            foreach(var n in peers){
                set(n,"peek",true);Call(n,"Draw",false,false);n.UpdateLayout();
                Call(n,"SetHourlyHover",true);n.UpdateLayout();
                if((bool)Get(n,"hourlyOpen")||Detail(n)!=null)previews++;
                set(n,"peek",false);set(n,"opened",true);set(n,"view",home);
                Call(n,"Draw",false,false);n.UpdateLayout();
            }
            await Task.Delay(345);
            bool open=false;
            foreach(int ms in new[]{369,45,106,69,49,38,365,340,357,342}){
                open=!open;
                foreach(var n in peers)Turn(n,open);
                await Task.Delay(ms);
                foreach(var n in peers)Check(n,open,ms);
            }
        }
        stage("calm",true,true);
        await Task.Delay(490);
        for(int k=0;k<3;k++){GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();await Task.Delay(88);}
        retained=weak.Count(w=>w.IsAlive);
        Log(FormattableString.Invariant($"FORECAST flips={flips} shown={opened} previewLeak={previews} rebuilt={shifts} cut={ghost} jump={jump:F3} shift={anchor:F3} height={range:F2} departures={painted} bad={wrong} hits={miss} uia={auto} retained={retained}"));
        Yes(opened>6&&previews==0&&wrong==0&&miss==0&&auto==0&&range>72,"weather-only, task, and music panels retain four readable hit areas");
        Yes(shifts==0&&anchor<.85&&(!animated||painted>2&&ghost==0&&jump<.02),"forecast enters and retracts in place, with midflight reversal");
        Yes(retained==0,"no previous forecast layers retained");
    }
}
