using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;
using Bounds=System.Drawing.Rectangle;

static partial class Integration
{
    // Combine the actual UI components. All message, weather and album data is
    // synthetic. No shell shortcuts or transport commands are invoked.
    static async Task MonitorStack(Window main,Window[] peers,Assembly a){
        object New(string type,params object?[] values)=>Activator.CreateInstance(a.GetType("Island."+type)!,values)!;
        object View(string id)=>Enum.Parse(a.GetType("Island.View")!,id);
        var prefs=Get(main,"prefs");
        void Pref(string name,object value)=>prefs.GetType().GetProperty(name,Access)!.SetValue(prefs,value);
        var logic=Get(main,"logic");
        var agent=New("CodexState",true,"5 小时剩余 80%","本周剩余 76%","正在执行",
            Enumerable.Range(1,9).Select(i=>$"渲染第 {i} 页 · 测试区域改变时各控件的显示和交互位置").ToArray(),true);
        var media=New("MediaInfo","试音 · 我们在伸延的山谷和晨光中醒来","岛屿电台的周六清晨演播室",true,
            TimeSpan.FromSeconds(69),TimeSpan.FromSeconds(240),true,true,true,CoverScene(false));
        var city=((Array)a.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,61,-15,true));
        Pref("MessagesEnabled",true);Pref("Body",true);Pref("SmartDisplays",false);
        Call(main,"InstallHourlyFixture");
        var files=(List<string>)Get(main,"shelf").GetType().GetProperty("Files")!.GetValue(Get(main,"shelf"))!;
        int total=0,errors=0,checkedButtons=0,hours=0,panels=0;
        double over=0;
        void Check(bool ok,string text){total++;if(!ok&&errors++<25)Log("FAIL "+text);}
        foreach(var n in peers){
            var real=((Forms.Screen)Get(n,"display")).Bounds;
            var id=(nint)Get(n,"handle");var dpi=WindowDpi(id);
            var frame=(Grid)Get(n,"frame");
            var shell=(FrameworkElement)Get(n,"shell");
            var content=(FrameworkElement)Get(n,"content");
            var page=(Border)Get(n,"page");
            var messages=(Border)Get(n,"notices");
            void Set(string key,object? value)=>n.GetType().GetField(key,Access)!.SetValue(n,value);
            void Redraw(){Call(n,"Draw",false,false);n.UpdateLayout();}
            Set("agent",agent);Set("media",media);
            object? Water()=>Get(n,"hourlyHost");
            foreach(var (w,h) in new[]{(570,388),(746,436),(981,461),(840,499),(450,284),(1100,700)}){
                var width=(int)Math.Round(w*dpi/96d);var height=(int)Math.Round(h*dpi/96d);
                var target=new Bounds(real.Left+(real.Width-width)/2,real.Top,width,height);
                Call(n,"ApplyViewport",target,target,dpi);
                await RenderTurn(n,48);
                Call(n,"Collapse");Call(logic,"Clear");
                Pref("Floating",w%2==0);
                string id0=$"{dpi}-{w}x{h} ";
                void Prove(string action,bool panel){
                    n.UpdateLayout();
                    string key=id0+action;
                    var box=frame.Clip.Bounds;
                    var b=HostBox(n);
                    Point point=frame.PointToScreen(new Point(frame.ActualWidth*.5,box.Bottom));
                    var delta=point.Y-b.Bottom;
                    over=Math.Max(over,delta);
                    Check(delta<.9&&box.Height>40&&box.Width>120,$"{key} outer {box} delta={delta:F3}");
                    Check(shell.ActualHeight+1.2>=content.ActualHeight&&shell.ActualWidth+1.2>=content.ActualWidth,
                        $"{key} shell={shell.RenderSize} content={content.RenderSize}");
                    Check(messages.Child is ScrollViewer{ViewportHeight:>=39},$"{key} no room for message, height {messages.ActualHeight}");
                    var texts=Nodes(messages).OfType<TextBlock>().Where(t=>t.Text.Contains("演示样例消息")).ToArray();
                    Check(texts.Length==2&&texts.All(t=>t.TextWrapping==TextWrapping.Wrap&&t.TextTrimming==TextTrimming.None),
                        key+" message bodies present and can wrap");
                    if(texts.Length>0){
                        var first=texts[0].TranslatePoint(new Point(3,10),messages);
                        Check(first.Y>=0&&first.Y<messages.ActualHeight&&first.X<messages.ActualWidth&&first.X>0,
                            $"{key} leading message body visible {first} viewport={messages.RenderSize}");
                    }
                    foreach(var control in Nodes(page).OfType<Button>().Where(v=>v.IsVisible&&v.IsEnabled)){
                        bool scrolling=Nodes(page).OfType<ScrollViewer>().Any(v=>v.ScrollableHeight>.1&&v.IsAncestorOf(control));
                        if(scrolling)continue;
                        var middle=control.TranslatePoint(new Point(control.ActualWidth*.5,control.ActualHeight*.5),frame);
                        Check(box.Contains(middle)&&control.ActualHeight>=12,$"{key} control {middle} outside {box}");
                        checkedButtons++;
                    }
                    var title=Water() as StackPanel;
                    if(!panel){
                        Check(title==null||title.Children.Count<2,key+" forecast falsely open in preview");
                    }else{
                        panels++;
                        var nav=(FrameworkElement)Get(n,"navigationRail");
                        var pt=nav.TranslatePoint(new Point(nav.ActualWidth-13,nav.ActualHeight-4),frame);
                        Check(box.Contains(pt),$"{key} nav foot {pt} outside frame {box}");
                    }
                }
                files.Add("IslandFixture.txt");
                Set("peek",true);Redraw();
                foreach(var app in new[]{"QQ","微信"})Call(main,"ReceiveMessage",app+" · 演示",string.Join("\n",Enumerable.Repeat("演示样例消息，检查小屏上的阅读及滚动位置。",35)));
                foreach(int delta in new[]{0,-120,120}){
                    if(delta!=0)Call(n,"SwitchHoverView",delta,new Point(300,28));
                    Redraw();Prove("preview-"+Get(n,"hoverView"),false);
                }
                files.Clear();
                foreach(var tab in new[]{"Home","Player","Settings","History","Tools","Location"}){
                    Call(n,"Open",View(tab));Redraw();Prove(tab,true);
                    if(tab=="History"&&messages.Child is ScrollViewer list){
                        var tail=Nodes(messages).OfType<TextBlock>().Last(t=>t.Text.Contains("演示样例消息"));
                        list.ScrollToBottom();await RenderTurn(n,85);
                        var point=tail.TranslatePoint(new Point(3,tail.ActualHeight-9),messages);
                        Check(list.VerticalOffset>0&&point.Y>0&&point.Y<messages.ActualHeight,$"{id0} read through last line {point} viewport {messages.RenderSize}");
                        // Later tab cases inspect the top of the same message.
                        // Restore it explicitly; a redraw now preserves reading.
                        list.ScrollToTop();await RenderTurn(n,72);
                        Check(list.VerticalOffset<1,id0+" back to first message");
                    }
                    if(tab=="Home"&&Water()!=null){
                        Call(n,"SetHourlyHover",true);Redraw();
                        var strip=Water() as StackPanel;
                        Check(strip?.Children.Count==2,id0+"hourly strip revealed after opening");
                        hours++;Prove("forecast",true);
                    }
                }
                Call(n,"Collapse");Call(logic,"Clear");Redraw();
                Log("STACK "+id0+" total="+total+" errors="+errors);
            }
            Call(n,"AlignWindow");await RenderTurn(n);
        }
        Log($"COMBINED checks={total} buttons={checkedButtons} panels={panels} forecast={hours} maxBottomOverflowPx={over:F2} errors={errors}");
        Yes(hours>=peers.Length*6&&checkedButtons>peers.Length*160,"full combined examples");
        Yes(errors==0,"combined adaptive surface and notice bounds");
    }
}
