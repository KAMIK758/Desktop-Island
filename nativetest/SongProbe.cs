using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Reflection;
using System.Linq;
using System.Collections.Generic;

static partial class Integration
{
    static async Task SongProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        var player=Enum.Parse(main.GetType().GetNestedType("HoverView",BindingFlags.NonPublic)!,"Player");
        bool animate=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        static IEnumerable<AutomationPeer> Walk(AutomationPeer root){
            yield return root;
            var children=root.GetChildren();
            if(children!=null)foreach(var child in children)foreach(var item in Walk(child))yield return item;
        }
        static IEnumerable<Button> Buttons(Window n)=>DescendantButtons((Border)Get(n,"page"))
            .Where(b=>AutomationProperties.GetName(b)=="打开播放应用");
        static Rect Location(FrameworkElement b,Window n)=>b.TransformToAncestor(n).TransformBounds(new Rect(b.RenderSize));
        static Dictionary<string,(double x,double opacity)> Ink(Window n){
            var page=(FrameworkElement)Get(n,"page");
            var ink=new Dictionary<string,(double x,double opacity)>();
            foreach(var t in Nodes(page).OfType<TextBlock>().Where(e=>e.Text.StartsWith("第"))){
                var area=Location(t,n);
                double alpha=1;
                for(DependencyObject? i=t;i is UIElement e&&i!=page;i=VisualTreeHelper.GetParent(i)){
                    alpha*=e.Opacity;
                    if(e.ClipToBounds&&!Location((FrameworkElement)e,n).IntersectsWith(area)){alpha=0;break;}
                }
                if(alpha>.14)ink[t.Text]=(area.Left,alpha);
            }
            return ink;
        }
        static string Geometry(Window n){
            var page=(FrameworkElement)Get(n,"page");
            return string.Join(" + ",Nodes(page).OfType<TextBlock>().Where(t=>t.Text.StartsWith("第")).Select(t=>{
                var lane=VisualTreeHelper.GetParent(VisualTreeHelper.GetParent(t)) as FrameworkElement;
                if(lane==null)return "none";
                var area=Location(t,n);
                var slot=Location(lane,n);
                var parent=(FrameworkElement)VisualTreeHelper.GetParent(t);
                return FormattableString.Invariant($"{t.Text.Split(' ')[0]} {area.X:F1}..{area.Right:F1} a={t.Opacity*parent.Opacity:F2} in {slot.X:F1}..{slot.Right:F1} clip={lane.ClipToBounds}");
            }));
        }
        var one=CoverScene(true);var two=CoverScene(false);
        int total=0,missed=0,extra=0,lost=0,kept=0,dirty=0,identity=0,moved=0,boundary=0;
        double displacement=0,light=0;
        foreach(bool pill in new[]{true,false}){
            stage("duet",pill,true);
            foreach(var n in peers){
                set(n,"peek",true);set(n,"hoverView",player);Call(n,"Draw",false,false);n.UpdateLayout();
            }
            await Task.Delay(338);
            var key=peers.ToDictionary(n=>n,n=>Buttons(n).Single());
            var rect=peers.ToDictionary(n=>n,n=>Location(key[n],n));
            void Inspect(Window n){
                var keys=Buttons(n).ToArray();
                if(keys.Length!=1)extra++;
                if(!keys.Contains(key[n]))identity++;
                if(keys.Length>0&&(Location(keys.Last(),n).TopLeft-rect[n].TopLeft).Length>.05)moved++;
                foreach(var p in new[]{.13,.5,.87}){
                    var r=rect[n];
                    var hit=n.InputHitTest(new Point(r.Left+r.Width*p,r.Top+r.Height*.5))as DependencyObject;
                    total++;
                    if(hit==null||!keys.Any(b=>hit==b||b.IsAncestorOf(hit)))missed++;
                }
            }
            int j=0;
            foreach(int ms in new[]{310,81,60,51,70,36,120,44,158,72,85,345,348}){
                j++;
                string title=$"第{j}首"+(j%3==1?" · 海上晨风与落日的长篇间奏，沿途看海":" · 雨");
                object Song(bool art)=>Activator.CreateInstance(a.GetType("Island.MediaInfo")!,title,"乐团 "+j,true,
                    TimeSpan.FromSeconds(3),TimeSpan.FromSeconds(222),true,true,true,art?one:two)!;
                foreach(var n in peers){
                    var before=Ink(n);var prior=Geometry(n);Call(n,"ExpectTrack",j%4<2?1:-1,"");
                    Call(n,"Music",Song(j%2==0));n.UpdateLayout();
                    var after=Ink(n);
                    foreach(var (label,pose) in before){
                        if(!after.TryGetValue(label,out var next)){lost++;Log($"LOST {j} {label} prior={prior} after={Geometry(n)}");continue;}
                        kept++;displacement=Math.Max(displacement,Math.Abs(next.x-pose.x));
                        light=Math.Max(light,Math.Abs(next.opacity-pose.opacity));
                    }
                    Inspect(n);
                    if(j==1||j==5){
                        var root=UIElementAutomationPeer.CreatePeerForElement(n)!;
                        var count=Walk(root).Count(q=>q.GetName()=="打开播放应用"&&q.GetAutomationControlType()==AutomationControlType.Button);
                        if(count!=1)boundary++;
                    }
                }
                await Task.Delay(24);
                foreach(var n in peers){
                    if(j%3==0){Call(n,"Music",Song(j%2!=0));n.UpdateLayout();}
                    Inspect(n);
                }
                await Task.Delay(ms-24);
                foreach(var n in peers)Inspect(n);
            }
            foreach(var n in peers){
                n.UpdateLayout();
                if(((System.Collections.ICollection)Get(n,"trackSlides")).Count>0||Buttons(n).Count()!=1)dirty++;
            }
        }
        Log(FormattableString.Invariant($"SONGS points={total} miss={missed} extra={extra} replaced={identity} moved={moved} a11y={boundary} retained={kept} lost={lost} jump={displacement:F3} alpha={light:F3} dirty={dirty}"));
        Yes(total>=224&&missed==0&&extra==0&&identity==0&&moved==0&&boundary==0,"stationary shortcut across track changes and late artwork");
        Yes(!animate||kept>=12&&lost==0&&displacement<.1&&light<.015,"repeated changes hand over every visible title in place");
        Yes(dirty==0,"all track animation layers released");
    }
}
