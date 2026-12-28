using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

static partial class Integration
{
    static async Task SwipeProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var prefs=Get(main,"prefs");
        var locations=CurrentWindows(main);
        void Pref(string id,object value)=>prefs.GetType().GetProperty(id,Access)!.SetValue(prefs,value);
        int slides=0,keys=0,moves=0,misfire=0,stale=0,cramped=0,rebuilds=0,turns=0;
        double drift=0,bodyShift=0,low=1;
        bool moving=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        static string Label(Button key)=>AutomationProperties.GetName(key);
        static Point Center(Button key,UIElement parent)=>key.TranslatePoint(new Point(key.ActualWidth*.5,key.ActualHeight*.5),parent);
        static bool Belongs(Window n,Button key,Point point)=>n.InputHitTest(point) is DependencyObject at&&(at==key||key.IsAncestorOf(at));
        void Jump(Window n,int delta){
            Call(n,"SwitchHoverView",delta,new Point(n.Width*.5,38));n.UpdateLayout();
        }
        foreach(bool pill in new[]{false,true}){
            // Non-paths use placeholder art. Never start anything, read files
            // or connect to a real media session.
            Pref("Launch",Enumerable.Range(1,11).Select(i=>"样例"+i).ToList());Pref("WheelReturn",false);
            stage("duet",pill,true);
            foreach(var n in locations){set(n,"peek",true);Call(n,"Draw",false,false);n.UpdateLayout();}
            await Task.Delay(140);
            foreach(int delta in new[]{-120,120,-120,120}){
                var tests=new List<(Window n,UIElement scope,Button key,Point origin)>();
                foreach(var n in locations){
                    Jump(n,delta);slides++;
                    var body=(FrameworkElement)Get(n,"previewBody");
                    var scope=(FrameworkElement)Get(n,"page");
                    var list=DescendantButtons(body).Where(b=>b.IsEnabled&&b.IsVisible).ToArray();
                    if(list.Length<(delta>0?9:3))cramped++;
                    foreach(var key in list)tests.Add((n,scope,key,Center(key,scope)));
                }
                await Task.Delay(33);
                foreach(var n in locations){
                    var body=(FrameworkElement)Get(n,"previewBody");
                    bodyShift=Math.Max(bodyShift,Math.Abs(body.RenderTransform.Value.OffsetY));
                    low=Math.Min(low,body.Opacity);
                    var lead=n.GetType().GetField("previewLead",Access)?.GetValue(n) as FrameworkElement;
                    if(lead!=null&&(-Math.Sign(delta)*lead.RenderTransform.Value.OffsetY)>.6)moves++;
                    if(((Border)Get(n,"outgoing")).Child!=null)stale++;
                }
                foreach(var (n,scope,key,prior) in tests)drift=Math.Max(drift,(prior-Center(key,scope)).Length);
                await Task.Delay(315);
                foreach(var (n,scope,key,prior) in tests){
                    var center=Center(key,scope);
                    drift=Math.Max(drift,(prior-center).Length);keys++;
                    var settled=scope.TranslatePoint(center,n);
                    if(!Belongs(n,key,settled))misfire++;
                    var body=(FrameworkElement)Get(n,"previewBody");
                    if(body.OpacityMask!=null||body.Opacity!=1||!body.RenderTransform.Value.IsIdentity)stale++;
                }
                if(delta<=0)continue;
                foreach(var n in locations){
                    var body=(FrameworkElement)Get(n,"previewBody");
                    var next=DescendantButtons(body).Single(b=>Label(b)=="下一页");
                    next.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));n.UpdateLayout();
                    await Task.Delay(27);
                    var grid=(Panel)Get(n,"favoriteCells");
                    if((int)Get(n,"favoritePage")!=1||grid.Children.Count!=3)cramped++;
                    if(grid.Children.OfType<Button>().All(b=>b.Content is FrameworkElement f&&
                        (f.RenderTransform.Value.OffsetX>2||f.Opacity<.86)))turns++;
                }
                await Task.Delay(294);
                foreach(var n in locations){
                    var body=(FrameworkElement)Get(n,"previewBody");
                    DescendantButtons(body).Single(b=>Label(b)=="上一页").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));n.UpdateLayout();
                }
                await Task.Delay(144);
            }
            foreach(int delta in new[]{-120,120,-120,120,-120,120,-120}){
                foreach(var n in locations)Jump(n,delta);
                await Task.Delay(38);
                foreach(var n in locations){
                    Call(n,"Draw",true,false);n.UpdateLayout();rebuilds++;
                    if((bool)Get(n,"opened")||Get(n,"hoverView").ToString()!=(delta>0?"Apps":"Player"))stale++;
                }
            }
            await Task.Delay(296);
            foreach(var n in locations){
                Pref("WheelReturn",true);
                Jump(n,120);
                if(Get(n,"hoverView").ToString()!="Overview")stale++;
                Call(n,"Collapse");
            }
        }
        Log(FormattableString.Invariant($"SWIPE switches={slides} keys={keys} moved={drift:F3} offset={bodyShift:F2} direction={moves} alpha={low:F2} tapMiss={misfire} short={cramped} residual={stale} flips={turns} refreshed={rebuilds}"));
        Yes(keys>=48&&misfire==0&&cramped==0,"paging and player controls stay usable on both displays");
        Yes(drift<.08&&bodyShift<.01,"switching the preview never shifts any button hit target");
        Yes(!moving||moves==slides&&turns*2==slides,"directional entrance for the player, applications, and page turns");
        Yes(stale==0,"no abandoned overview content, mask, or state after reversal");
    }
}
