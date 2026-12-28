using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using Bounds=System.Drawing.Rectangle;

static partial class Integration
{
    // Keep list operations accessible after a real WPF reflow. No file or
    // clipboard is opened by the test. Wheel events target this process only.
    static async Task MonitorLists(Window main,Window[] peers,Assembly a){
        var prefs=Get(main,"prefs");
        void Pref(string k,object value)=>prefs.GetType().GetProperty(k,Access)!.SetValue(prefs,value);
        Pref("MessagesEnabled",true);Pref("Body",true);Pref("SmartDisplays",false);
        var logic=Get(main,"logic");Call(logic,"Clear");
        var shelf=Get(main,"shelf");
        var files=(List<string>)shelf.GetType().GetProperty("Files")!.GetValue(shelf)!;
        files.AddRange(Enumerable.Range(1,12).Select(i=>$"Fixture-{i}.test"));
        for(int i=0;i<9;i++)Call(main,"ReceiveMessage","微信 · 测试"+i,"适配后的长列表 "+i+"\n在本机测试窗口里滚动");
        int errors=0,checks=0,wheels=0;
        void Check(bool ok,string name){checks++;if(!ok&&errors++<22)Log("FAIL "+name);}
        foreach(var n in peers){
            var screen=((Forms.Screen)Get(n,"display")).Bounds;
            var dpi=WindowDpi((nint)Get(n,"handle"));
            var page=(Border)Get(n,"page");
            var frame=(FrameworkElement)Get(n,"frame");
            void Set(string k,object value)=>n.GetType().GetField(k,Access)!.SetValue(n,value);
            foreach(string tab in new[]{"History","Location","Shelf","Clipboard"}){
                Call(n,"Open",Enum.Parse(a.GetType("Island.View")!,tab));
                if(tab=="Clipboard")Set("clipboard",Enumerable.Range(1,12).Select(i=>$"仅在本地测试的第 {i} 条示例").ToArray());
                Call(n,"Draw",false,false);n.UpdateLayout();
                var active=page.Child;
                foreach(int h in new[]{700,435,477,502,431,581}){
                    var target=new Bounds(screen.Left,screen.Top,screen.Width,(int)Math.Round(h*dpi/96d));
                    Call(n,"ApplyViewport",target,target,dpi);
                    await RenderTurn(n,86);
                    var tag=$"{dpi}-{tab}-{h} ";
                    var scrolls=Nodes(page).OfType<ScrollViewer>().Where(s=>s.IsVisible&&s.ScrollableHeight>.9).ToArray();
                    var stack=Nodes(page).OfType<StackPanel>().First(s=>s.Children.OfType<ScrollViewer>().Any(z=>z.Tag==null));
                    var native=stack.Children.OfType<ScrollViewer>().First(z=>z.Tag==null);
                    var action=(FrameworkElement)stack.Children[stack.Children.Count-1];
                    var foot=action.TranslatePoint(new Point(action.ActualWidth*.5,action.ActualHeight-1),frame);
                    var rail=(FrameworkElement)Get(n,"navigationRail");
                    double railY=rail.TranslatePoint(new Point(),frame).Y;
                    Check(active==page.Child&&scrolls.Length<=1,tag+"at most one scrollbar in the panel body, actual="+scrolls.Length);
                    Check(foot.Y<=railY+.5&&frame.Clip.Bounds.Contains(foot),tag+$"footer at {foot.Y:F2}, tab bar starts at {railY:F2}");
                    Check(native.ViewportHeight>=54&&native.ActualHeight<=native.MaxHeight+.9,tag+"meaningful list height "+native.ActualHeight);
                    if(h==435&&native.ScrollableHeight>3){
                        native.ScrollToTop();await RenderTurn(n,45);
                        native.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice,Environment.TickCount,-120){RoutedEvent=UIElement.MouseWheelEvent,Source=native});
                        await RenderTurn(n,320);wheels++;
                        Check(native.VerticalOffset>2,tag+"wheel reaches list");
                        native.ScrollToBottom();await RenderTurn(n,65);
                        Check(native.VerticalOffset+.9>=native.ScrollableHeight,tag+"final row reachable");
                    }
                    if(h>=580)Check(Math.Abs(native.MaxHeight-(tab switch{"History"=>254d,"Location"=>141d,"Shelf"=>188d,_=>220d}))<.05,
                        tag+"full list height restored");
                }
            }
            Call(n,"Collapse");Call(n,"AlignWindow");
        }
        Log($"LISTS checks={checks} wheel={wheels} errors={errors}");
        Yes(wheels>=peers.Length*3&&errors==0,"list viewport regression");
    }
}
