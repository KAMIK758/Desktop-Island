using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using Bounds=System.Drawing.Rectangle;

static partial class Integration
{
    static async Task ForecastResize(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        int tests=0,collisions=0,lost=0;
        stage("duet",true,true);Call(main,"InstallHourlyFixture");
        foreach(var n in peers){
            set(n,"opened",true);set(n,"peek",false);set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Home"));
            Call(n,"Draw",false,false);n.UpdateLayout();Call(n,"SetHourlyHover",true);n.UpdateLayout();
        }
        await Task.Delay(431);
        var old=peers.ToDictionary(n=>n,n=>Get(n,"hourlyHost"));
        foreach(int h in new[]{385,635,447,632,296,476,416,610}){
            foreach(var n in peers){
                var real=((Forms.Screen)Get(n,"display")).Bounds;
                var dpi=WindowDpi((nint)Get(n,"handle"));
                var width=(int)Math.Round(807*dpi/96d);
                var target=new Bounds(real.Left+(real.Width-width)/2,real.Top,width,(int)Math.Round(h*dpi/96d));
                Call(n,"ApplyViewport",target,target,dpi);
            }
            await Task.Delay(385);
            foreach(var n in peers){
                var area=(StackPanel)Get(n,"hourlyHost");
                if(old[n]!=area||!(bool)Get(n,"hourlyOpen"))lost++;
                foreach(string pct in new[]{"10%","30%","75%","45%"}){
                    var t=Nodes(area).OfType<TextBlock>().Single(t=>t.Text==pct);
                    var spot=t.TranslatePoint(new Point(t.ActualWidth/2,t.ActualHeight/2),n);
                    var hit=n.InputHitTest(spot)as DependencyObject;
                    tests++;
                    if(hit==null||hit!=area&&!area.IsAncestorOf(hit))collisions++;
                }
            }
        }
        foreach(var n in peers){Call(n,"Collapse");Call(n,"AlignWindow");}
        Log($"FORECAST RESIZE checks={tests} outside={collisions} resets={lost}");
        Yes(tests>=32&&collisions==0&&lost==0,"all four hours survive changes to monitor size without rebuilding the view");
    }

    static async Task ForecastFit(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var peers=CurrentWindows(main);
        int scenarios=0,count=0,miss=0,held=0,stuck=0,prior=0,cropped=0,extra=0;
        var home=Enum.Parse(a.GetType("Island.View")!,"Home");
        var longWork=Activator.CreateInstance(a.GetType("Island.CodexState")!,true,"本周剩余 78%","","正在执行",
            Enumerable.Range(0,12).Select(i=>"测试任务 "+i).ToArray(),true)!;
        var paused=Activator.CreateInstance(a.GetType("Island.MediaInfo")!,"回到山间","岛屿电台",false,
            TimeSpan.FromSeconds(1),TimeSpan.FromSeconds(90),true,true,true,CoverScene(true))!;
        StackPanel Host(Window n)=>(StackPanel)Get(n,"hourlyHost");
        static ScrollViewer? Scroll(DependencyObject node){
            for(var current=node;current!=null;current=VisualTreeHelper.GetParent(current))
                if(current is ScrollViewer v)return v;
            return null;
        }
        static bool PointIn(Window n,Point point,FrameworkElement target){
            var hit=n.InputHitTest(point) as DependencyObject;
            return hit!=null&&(target==hit||target.IsAncestorOf(hit));
        }
        foreach(var mode in new[]{"duet","work","sky"}){
            foreach(int height in new[]{635,457,396,326,292,240}){
                stage(mode,height%2==0,true);Call(main,"InstallHourlyFixture");
                foreach(var n in peers){
                    var real=((Forms.Screen)Get(n,"display")).Bounds;
                    var dpi=WindowDpi((nint)Get(n,"handle"));
                    var w=(int)Math.Round((height==326?492:842)*dpi/96d);
                    var target=new Bounds(real.Left+(real.Width-w)/2,real.Top,w,(int)Math.Round(height*dpi/96d));
                    Call(n,"ApplyViewport",target,target,dpi);
                    if(mode=="work"){set(n,"agent",longWork);set(n,"media",paused);}
                    set(n,"opened",true);set(n,"peek",false);set(n,"view",home);
                    Call(n,"Draw",false,false);n.UpdateLayout();
                }
                await Task.Delay(102);
                foreach(var n in peers){
                    var host=Host(n);
                    if(Scroll(host) is {} roll){
                        double y=host.TranslatePoint(new Point(0,host.ActualHeight),roll).Y;
                        if(y>roll.ViewportHeight)roll.ScrollToVerticalOffset(roll.VerticalOffset+y-roll.ViewportHeight);
                    }
                }
                await Task.Delay(102);
                var list=peers.Select(n=>Host(n).TranslatePoint(new Point(72,Host(n).ActualHeight*.54),n)).ToArray();
                foreach(var n in peers){
                    var area=Host(n);
                    if(!PointIn(n,list[Array.IndexOf(peers,n)],area))prior++;
                    Call(n,"SetHourlyHover",true);n.UpdateLayout();
                }
                await Task.Delay(431);
                foreach(var n in peers){
                    scenarios++;
                    var area=Host(n);
                    var v=Scroll(area);
                    var row=area.Children[1] as FrameworkElement;
                    var point=list[Array.IndexOf(peers,n)];
                    bool still=PointIn(n,point,area);
                    if(!still)held++;
                    var bottom=area.TranslatePoint(new Point(0,area.ActualHeight),v??(FrameworkElement)n).Y;
                    bool cut=v!=null&&bottom>v.ViewportHeight+2;
                    if(cut)cropped++;
                    int bad=0;
                    foreach(string pct in new[]{"10%","30%","75%","45%"}){
                        var value=Nodes(row).OfType<TextBlock>().Single(t=>t.Text==pct);
                        var at=value.TranslatePoint(new Point(value.ActualWidth/2,value.ActualHeight/2),n);
                        count++;if(!PointIn(n,at,area)){bad++;miss++;}
                    }
                    if(cut||!still||bad>0)Log(FormattableString.Invariant($"CROP {mode} {height} y={bottom:F1} view={v?.ViewportHeight:F1} offset={v?.VerticalOffset:F1} limit={v?.ScrollableHeight:F1} hover={still} lost={bad}"));
                    if(row?.Opacity<.99)extra++;
                    Call(n,"SetHourlyHover",false);n.UpdateLayout();
                }
                await Task.Delay(371);
                foreach(var n in peers)if(Host(n).Children.Count!=1||(bool)Get(n,"hourlyOpen"))stuck++;
            }
        }
        foreach(var n in peers){Call(n,"Collapse");Call(n,"AlignWindow");}
        Log($"FORECAST FIT layouts={scenarios} tokens={count} clipped={cropped} lost={miss} left={held} before={prior} opaque={extra} pending={stuck}");
        Yes(scenarios>=18&&count==4*scenarios&&miss==0&&cropped==0,"bottom probabilities are visible after open even on a small work area");
        Yes(prior==0&&held==0&&extra==0&&stuck==0,"hover remains on the weather region through the move");
    }
}
