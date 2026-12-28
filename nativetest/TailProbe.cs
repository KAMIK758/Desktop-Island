using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Linq;
using System.Threading.Tasks;

static partial class Integration
{
    static async Task TailProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int changes=0,shifts=0,split=0,residual=0,active=0;
        double worst=0;
        var peers=CurrentWindows(main);
        var logic=Get(main,"logic");
        void Tab(Window n,string target,bool move){
            set(n,"opened",true);set(n,"peek",false);set(n,"view",Enum.Parse(a.GetType("Island.View")!,target));
            set(n,"clipboard",target=="Clipboard"?Enumerable.Repeat("本机的演示条目",9).ToArray():Array.Empty<string>());
            Call(n,"Draw",move,false);n.UpdateLayout();
        }
        double Top(Window n)=>((FrameworkElement)Get(n,"navigationRail")).TranslatePoint(new Point(),(UIElement)Get(n,"shell")).Y;
        void Mutate(Action alter){
            var previous=peers.Select(Top).ToArray();alter();
            for(int i=0;i<peers.Length;i++){
                var n=peers[i];n.UpdateLayout();
                var step=Math.Abs(Top(n)-previous[i]);worst=Math.Max(worst,step);
                if(step>2.25)shifts++;
                changes++;
                var cards=(Border)Get(n,"notices");
                if(cards.Child==null)continue;
                var gap=cards.TranslatePoint(new Point(),(UIElement)Get(n,"shell")).Y-Top(n)-32;
                if(gap<10||gap>18)split++;
                active++;
            }
        }
        foreach(bool pill in new[]{false,true}){
            stage("work",pill,true);
            foreach(int offset in new[]{25,48,81,133})foreach(bool reverse in new[]{true,false}){
                foreach(var n in peers){
                    Tab(n,reverse?"Clipboard":"Shelf",false);
                    Tab(n,reverse?"Shelf":"Clipboard",true);
                }
                await Task.Delay(offset);
                Mutate(()=>Call(main,"Notify","本机演示","",3));
                await Task.Delay(39);
                Mutate(()=>{
                    Call(logic,"Clear");
                    foreach(var n in peers)Call(n,"Draw",true,true);
                });
                await Task.Delay(29);
                Mutate(()=>{
                    foreach(var n in peers)Tab(n,reverse?"Tools":"Home",true);
                });
            }
            await Task.Delay(420);
            foreach(var n in peers){
                if(!((FrameworkElement)Get(n,"navigationRail")).RenderTransform.Value.IsIdentity||
                   !((FrameworkElement)Get(n,"notices")).RenderTransform.Value.IsIdentity||
                   !((FrameworkElement)Get(n,"shell")).ClipToBounds)residual++;
                Call(n,"Collapse");
            }
        }
        Log(FormattableString.Invariant($"TRAILER switches={changes} live={active} step={worst:F3} hops={shifts} split={split} residue={residual}"));
        Yes(active>=12&&changes>=48,"mixed notification and tab changes observed");
        Yes(shifts==0&&split==0&&residual==0,"incoming and expiring cards never displace or split the moving footer");
    }
}
