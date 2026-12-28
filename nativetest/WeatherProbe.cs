using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

static partial class Integration
{
    static async Task HourlyProbe(Window main,Assembly assembly){
        await Task.Delay(550);
        var prefs=Get(main,"prefs");
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0);
        object New(string type,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+type)!,values)!;
        void Set(string key,object? value)=>prefs.GetType().GetProperty(key)!.SetValue(prefs,value);
        Set("Floating",true);Set("Place",city);Set("Cached",New("Reading",city,DateTimeOffset.Now,2,18,true));
        Call(main,"InstallHourlyFixture");
        var state=New("CodexState",true,"本周剩余 72%","","正在执行",new[]{"天气悬停测试"},true);
        var members=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        var saved=Forms.Cursor.Position;
        await Task.Delay(420);
        var last=saved;
        bool Still()=>Forms.Cursor.Position==last&&Forms.Control.MouseButtons==Forms.MouseButtons.None;
        try{
            foreach(var n in members){
                var screen=(Forms.Screen)Get(n,"display");
                var hwnd=(nint)Get(n,"handle");
                double dpi=VisualTreeHelper.GetDpi(n).DpiScaleX;
                int mid=screen.Bounds.Left+screen.Bounds.Width/4;
                n.Topmost=true;n.Opacity=1;
                SetWindowPos(hwnd,-1,mid-(int)Math.Round(n.ActualWidth*dpi/2),screen.Bounds.Top,0,0,0x11);
                void Put(string field,object value)=>n.GetType().GetField(field,Access)!.SetValue(n,value);
                var desktop=n.GetType().GetField("desktop",Access)!;
                Put("desktop",Enum.Parse(desktop.FieldType,"Normal"));
                Put("agent",state);Put("peek",true);Call(n,"Draw",false,false);n.UpdateLayout();
                await Task.Delay(115);
                void MoveTo(FrameworkElement item,double y){
                    if(!Still())throw new OperationCanceledException("Pointer in use");
                    var p=item.PointToScreen(new Point(item.ActualWidth/2,y));
                    var pt=new System.Drawing.Point((int)p.X,(int)p.Y);
                    if(WindowFromPoint(pt)!=hwnd)throw new Exception("Not over our own test target");
                    Forms.Cursor.Position=last=pt;
                }
                StackPanel Row()=> (StackPanel)Get(n,"hourlyHost");
                bool Visible()=> (bool)Get(n,"hourlyOpen")&&Row().Children.Count>1&&Row().ActualHeight>90;
                foreach(bool panel in new[]{false,true}){
                    if(panel){
                        Call(n,"Open",Enum.Parse(assembly.GetType("Island.View")!,"Home"));
                        Call(n,"Draw",false,false);n.UpdateLayout();await Task.Delay(130);
                    }
                    var tag=screen.DeviceName+(panel?" panel":" hover");
                    if(panel)Yes(!Visible()&&!(bool)Get(n,"hourlyOpen"),tag+" waits for a separate weather hover");
                    MoveTo(Row(),12);await Task.Delay(520);
                    if(!panel){
                        Yes(!Visible()&&!(bool)Get(n,"hourlyOpen")&&Get(n,"shape").ToString()=="Peek",tag+" no precipitation on preview hover");
                        MoveTo((Grid)Get(n,"shell"),22);await Task.Delay(160);
                        continue;
                    }
                    Yes(Visible(),tag+" pointer opens four-hour view");
                    MoveTo(Row(),Row().ActualHeight-12);await Task.Delay(340);
                    Yes(Visible(),tag+" bottom forecast stays open");
                    MoveTo((Grid)Get(n,"shell"),22);await Task.Delay(470);
                    Yes(!Visible()&&!(bool)Get(n,"hourlyOpen"),tag+" leaving weather closes forecast");
                }
                MoveTo(Row(),12);await Task.Delay(45);
                Call(n,"Collapse");await Task.Delay(390);
                Yes(!(bool)Get(n,"hourlyOpen"),screen.DeviceName+" closing cancels pending dwell");
                n.Opacity=0;
            }
        }finally{if(Still())Forms.Cursor.Position=saved;}
    }
}
