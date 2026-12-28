using System;
using System.Collections;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;

static partial class Integration
{
    static async Task RowProbe(Window main,object home,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int count=0,broken=0,wrong=0,spare=0,clashes=0,guarded=0;
        foreach(bool pill in new[]{true,false}){
            foreach(string kind in new[]{"duet","song","sky","work","calm"}){
                stage(kind,pill,true);
                foreach(var n in CurrentWindows(main)){
                    set(n,"peek",true);Call(n,"Draw",false,false);n.UpdateLayout();
                }
                await Task.Delay(90);
                foreach(var n in CurrentWindows(main)){
                    // The preceding display injected an alert into shared state.
                    // Clear its visual hosts before staging the next opening.
                    set(n,"opened",false);set(n,"peek",true);
                    Call(n,"Draw",false,false);n.UpdateLayout();await Task.Delay(35);
                    var current=(Border)Get(n,"page");var old=(Border)Get(n,"outgoing");
                    var links=(IList)Get(n,"songLinks");
                    var frame=(FrameworkElement)Get(n,"frame");
                    set(n,"peek",false);set(n,"opened",true);set(n,"view",home);
                    Call(n,"Draw",true,false);n.UpdateLayout();
                    int expected=kind switch{"duet"=>7,"song"=>6,"sky"=>3,_=>5};
                    double jump=0;int samples=0;
                    var seen=links.Count;
                    var controls=Nodes(current).OfType<Button>().Where(b=>AutomationProperties.GetName(b) is "上一曲" or "暂停" or "下一曲").ToArray();
                    double Opacity(DependencyObject part){
                        double alpha=1;
                        for(var at=part;at!=null&&at!=frame;at=VisualTreeHelper.GetParent(at))
                            if(at is UIElement item)alpha*=item.Opacity;
                        return alpha;
                    }
                    var end=DateTime.UtcNow.AddMilliseconds(410);
                    while(DateTime.UtcNow<end){
                        if(links.Count>0){
                            foreach(var item in links){
                                var link=item!;
                                Border Part(string name)=>(Border)link.GetType().GetProperty(name,Access)!.GetValue(link)!;
                                Rect Bounds(UIElement b)=>b.TransformToAncestor(frame).TransformBounds(new Rect(b.RenderSize));
                                var a=Part("Before");var b=Part("After");
                                if(!old.IsAncestorOf(a)||!current.IsAncestorOf(b)||old.IsHitTestVisible)wrong++;
                                var r=Bounds(a);var s=Bounds(b);
                                double err=Math.Max((r.TopLeft-s.TopLeft).Length,Math.Abs(r.Height-s.Height));
                                jump=Math.Max(err,jump);
                                if(link.GetType().GetProperty("Kind",Access)?.GetValue(link)?.ToString()=="Codex"){
                                    foreach(var key in controls){
                                        if(Opacity(key)<.12)continue;
                                        guarded++;
                                        Rect overlap=Rect.Intersect(Bounds(key),s);
                                        if(!overlap.IsEmpty&&overlap.Height>1.1&&overlap.Width>2)clashes++;
                                    }
                                }
                                samples++;
                            }
                        }
                        await Task.Delay(11);
                    }
                    Log(FormattableString.Invariant($"ROWS {kind} pill={pill} dpi={VisualTreeHelper.GetDpi(n).PixelsPerInchY:F0} linked={seen} samples={samples} maxDrift={jump:F3}"));
                    count++;
                    if(seen!=expected||samples<seen*3||jump>.72)broken++;
                    if(links.Count!=0||old.Child!=null||current.Opacity!=1||!current.RenderTransform.Value.IsIdentity)spare++;
                    // Cancel on a new card and on immediate retargeting.
                    set(n,"opened",false);set(n,"peek",true);Call(n,"Draw",true,false);n.UpdateLayout();
                    await Task.Delay(53);
                    set(n,"peek",false);set(n,"opened",true);Call(n,"Draw",true,false);n.UpdateLayout();
                    await Task.Delay(33);
                    Call(n,"ReceiveMessage","微信 · 演示","本地提示");
                    Call(n,"Draw",false,false);n.UpdateLayout();
                    if(links.Count!=0||old.Child!=null||current.Opacity!=1||GetNull(n,"songArranged")!=null)spare++;
                    Call(Get(n,"logic"),"Clear");Call(n,"Collapse");Call(n,"Draw",false,false);n.UpdateLayout();
                }
            }
        }
        Log($"Rows cases={count} missing={broken} departingHits={wrong} leftovers={spare} overlap={clashes} compared={guarded}");
        Yes(wrong==0&&spare==0,"no hit on outgoing and all temporary layers released after interrupts");
        Yes(clashes==0&&guarded>10,"transport buttons never cross the moving task summary");
        Yes(broken==0,"shared rows stay on one trajectory on both displays");
        static object? GetNull(Window n,string k)=>n.GetType().GetField(k,Access)!.GetValue(n);
    }
}
