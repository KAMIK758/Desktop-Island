using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

static partial class Integration
{
    // Expire synthetic alerts to reach the real pending row without ever activating a chat app.
    static async Task PendingProbe(Window main,Assembly assembly){
        await Task.Delay(210);
        var peers=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        var prefs=Get(main,"prefs");
        var logic=Get(main,"logic");
        var errors=new List<string>();
        void Check(bool ok,string name){Log((ok?"OK ":"FAIL ")+name);if(!ok)errors.Add(name);}
        void Pref(string key,object value)=>prefs.GetType().GetProperty(key)!.SetValue(prefs,value);
        object New(string type,params object?[] args)=>Activator.CreateInstance(assembly.GetType("Island."+type)!,args)!;
        void Put(Window n,string field,object value)=>n.GetType().GetField(field,Access)!.SetValue(n,value);
        void Deliver(string label){
            Call(main,"ReceiveMessage",label+" · 本地样例","示例消息");Call(logic,"Expire",Environment.TickCount64+6000);
            Call(main,"ShowNotices");
        }
        Pref("MessagesEnabled",true);
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,71,-13,true));
        var empty=New("CodexState",true,"本周剩余 84%","","暂无任务",Array.Empty<string>(),true);
        empty.GetType().GetProperty("QuotaReset",Access)!.SetValue(empty,DateTimeOffset.Now.AddDays(6).AddHours(21).AddMinutes(4));
        var off=New("CodexState",false,"","","",Array.Empty<string>(),false);
        await (Task)Call(main,"LoadApps")!;
        foreach(var n in peers){
            n.Resources.MergedDictionaries.Clear();
            n.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
            int dpi=(int)Math.Round(VisualTreeHelper.GetDpi(n).PixelsPerInchX);
            var shell=(Grid)Get(n,"shell");
            var page=(Border)Get(n,"page");
            Button[] Buttons()=>Nodes(page).OfType<Button>().Where(b=>AutomationProperties.GetName(b) is "打开微信" or "打开QQ").ToArray();
            void Draw(){Call(n,"Draw",false,false);n.UpdateLayout();}
            Rect Bounds(FrameworkElement element)=>element.TransformToAncestor(n).TransformBounds(new Rect(element.RenderSize));
            bool Hit(Button b,double dx,double dy){
                var r=Bounds(b);var pt=new Point(r.Left+r.Width/2+dx,r.Top+r.Height/2+dy);
                var el=n.InputHitTest(pt) as DependencyObject;
                return (bool)Call(n,"OnIsland",pt)!&&el!=null&&(el==b||b.IsAncestorOf(el));
            }
            void Right(Button b)=>b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){
                RoutedEvent=Mouse.PreviewMouseDownEvent,Source=b});
            foreach(bool floating in new[]{true,false}){
                string id=(floating?"capsule":"waterfall")+"-"+dpi;
                Pref("Floating",floating);Call(logic,"Clear");Call(n,"Collapse");Call(n,"Agent",empty);
                Put(n,"peek",true);Draw();
                double before=shell.ActualHeight;
                void Verify(string stage,int count,bool shot=false){
                    n.UpdateLayout();
                    var buttons=Buttons();
                    var label=Nodes(page).OfType<TextBlock>().Single(t=>t.Text=="待查看");
                    var first=Bounds(buttons.First());var last=Bounds(buttons.Last());
                    double mid=(first.Left+last.Right)/2;
                    var key=id+" "+stage;
                    Log($"Measured {key} center error DIP={mid-n.ActualWidth/2:F2} target={first.Width:F2}x{first.Height:F2} icon={Bounds((FrameworkElement)buttons[0].Content).Width:F2}");
                    Check(buttons.Length==count&&Math.Abs(mid-n.ActualWidth/2)*dpi/96<=1.1,key+" group on island centerline");
                    Check(Bounds(label).Left<first.Left-34&&Math.Abs(Bounds(label).Top+Bounds(label).Height*.5-(first.Top+first.Height*.5))<1.5,key+" left label vertically centered");
                    Check(buttons.All(b=>Bounds((FrameworkElement)b.Content).Width>=21.4&&Bounds((FrameworkElement)b.Content).Height>=21.4),
                        key+" visible icons enlarged");
                    Check(buttons.All(b=>Hit(b,0,0)&&Hit(b,-15,0)&&Hit(b,15,0)&&Hit(b,0,15)&&Hit(b,0,-15)),key+" full padded targets");
                    if(count==2){
                        var pt=new Point(mid,first.Top+first.Height/2);
                        var gap=n.InputHitTest(pt) as DependencyObject;
                        Check(last.Left-first.Right>=4&&buttons.All(b=>gap!=b&&(gap==null||!b.IsAncestorOf(gap))),key+" gap does not hit a neighbor");
                    }
                    if(shot)Image(n,shell,id+"-"+stage,false);
                }
                Deliver("微信");Draw();Verify("wechat",1,true);
                Deliver("QQ");Draw();Verify("both",2,true);
                var left=Buttons().First();
                Check(AutomationProperties.GetName(left)=="打开微信"&&AutomationProperties.GetName(Buttons().Last())=="打开QQ",id+" stable app order");
                var original=Bounds(left);
                left.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                    RoutedEvent=Mouse.PreviewMouseDownEvent,Source=left});
                await Task.Delay(96);
                Check(Bounds(left)==original&&Hit(left,-15,0)&&Hit(left,0,-15),id+" pressed animation keeps hit bounds");
                left.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                    RoutedEvent=Mouse.PreviewMouseUpEvent,Source=left});
                left.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check((bool)Get(n,"peek")&&!(bool)Get(n,"opened"),id+" app click does not expand the shell");
                Right(left);n.UpdateLayout();
                // Do not rebuild the page here. Validate the actual alerts-only update.
                Verify("qq",1,true);
                Check(AutomationProperties.GetName(Buttons().Single())=="打开QQ",id+" only selected app cleared");
                Deliver("微信");Draw();Call(n,"Agent",off);Draw();Verify("weather",2,true);
                Call(n,"SwitchHoverView",-120,new Point(n.Width/2,30));Draw();Verify("player",2);
                Call(n,"SwitchHoverView",120,new Point(n.Width/2,30));Draw();Verify("apps",2);
                Call(n,"Collapse");Draw();
                bool Original()=>Buttons().Length==2&&Buttons().All(b=>Math.Abs(Bounds(b).Width-23)<1&&Math.Abs(Bounds((FrameworkElement)b.Content).Width-18)<1);
                Check(Original(),id+" compact targets unchanged");
                Call(n,"Open",Enum.Parse(assembly.GetType("Island.View")!,"Home"));Draw();
                Check(Original(),id+" open header targets unchanged");
                Call(n,"Collapse");Call(n,"Agent",empty);Put(n,"peek",true);Draw();
                Right(Buttons()[0]);n.UpdateLayout();Right(Buttons().Single());Draw();
                Check(Buttons().Length==0&&!Nodes(page).OfType<TextBlock>().Any(t=>t.Text=="待查看")&&Math.Abs(shell.ActualHeight-before)<1,id+" empty row leaves no gap");
                Call(n,"Collapse");
            }
        }
        if(errors.Count!=0)throw new InvalidOperationException(errors.Count+" failures; first "+errors.First());
    }
}
