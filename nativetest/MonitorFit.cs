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
    static void MonitorGeometry(Window win){
        var plan=win.GetType().GetMethod("PlanDisplay",BindingFlags.Static|BindingFlags.NonPublic);
        Yes(plan!=null,"independent physical monitor sizing policy");
        T Read<T>(object o,string key)=>(T)o.GetType().GetProperty(key,Access)!.GetValue(o)!;
        int total=0,scaled=0,shorter=0;
        foreach(var (w,h) in new (int,int)[]{(7680,4320),(5120,1440),(3840,2160),(3440,1440),
            (2560,1600),(2560,1440),(1920,1080),(1600,900),(1440,900),(1366,768),(1280,720),
            (1024,600),(800,600),(1080,1920),(1440,2560),(768,1366),(901,1601),(1215,901)})
        foreach(uint dpi in new uint[]{96,106,110,120,125,132,144,160,168,180,192,216,240,264,288,336,384,432,480})
        foreach(var (left,top) in new (int,int)[]{(0,0),(-w,-79),(2153,-h),(-5003,-h),(-4320,1081),(33417,90),(-38500,-1728)})
        foreach(int task in new[]{0,1,2,3,4}){
            int margin=(int)Math.Round(48*dpi/96d);
            var b=new Bounds(left,top,w,h);
            var work=Bounds.FromLTRB(b.Left+(task==1?margin:0),b.Top+(task==2?margin:0),
                b.Right-(task==3?margin:0),b.Bottom-(task==4?margin:0));
            var p=plan!.Invoke(null,new object[]{b,work,dpi})!;
            var rect=Read<Bounds>(p,"Pixels");
            double scale=Read<double>(p,"Scale"),capacity=Read<double>(p,"Capacity");
            double factor=dpi/96d;
            int room=work.Bottom-top;
            if(!b.Contains(rect)||rect.Top!=top||rect.Bottom>work.Bottom||rect.Width<=0||rect.Height<=0||
                Math.Abs((long)rect.Left+rect.Right-b.Left-b.Right)>1||
                !double.IsFinite(scale+capacity)||scale<=0||scale>1||capacity<410||capacity>576||
                Math.Abs(rect.Width-718*scale*factor)>1.05||Math.Abs(rect.Height-capacity*scale*factor)>1.1*factor||
                w>=Math.Ceiling(718*factor)+3&&room>=Math.Ceiling(432*factor)+3&&scale<.99999||
                w>=Math.Ceiling(718*factor)+3&&room>=Math.Ceiling(576*factor)+3&&Math.Abs(capacity-576)>.01)
                throw new Exception($"Invalid layout {dpi} for {b} work={work} got={rect} scale={scale} capacity={capacity}");
            total++;if(scale<.9999)scaled++;if(capacity<575.99)shorter++;
        }
        Log($"PROFILES {total} constrained={scaled} height-limited={shorter}");
        Yes(total==11970,"resolution, arbitrary DPI, negative coordinates, portrait and taskbar matrix");
    }
    static async Task MonitorFit(Window main,Window[] peers,Assembly assembly){
        object New(string name,params object[] args)=>Activator.CreateInstance(assembly.GetType("Island."+name,true)!,args)!;
        var prefs=Get(main,"prefs");
        void Pref(string key,object value)=>prefs.GetType().GetProperty(key,Access)!.SetValue(prefs,value);
        var state=New("PrivacyState",New("CaptureGroup",4,0,0,true),New("CaptureGroup",2,0,0,true));
        state.GetType().GetProperty("LocationActive",Access)!.SetValue(state,true);
        Call(main,"SetPrivacy",state,false);
        var agent=New("CodexState",true,"本周剩余 69%","","正在执行",new[]{"桌面缩放测试","窗口定位与边缘检查"},true);
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,2,-6,true));
        Pref("MessagesEnabled",true);Pref("Body",true);
        var logic=Get(main,"logic");
        var setViewport=main.GetType().GetMethod("ApplyViewport",Access);
        int failures=0;
        foreach(var n in peers){
            var display=(Forms.Screen)Get(n,"display");
            int changes=0;
            n.DpiChanged+=(_,e)=>{
                if(changes++<3)Log($"DPI_EVENT {e.OriginalSource?.GetType().Name} {e.OldDpi.PixelsPerInchX:F1}->{e.NewDpi.PixelsPerInchX:F1}");
            };
            string Details()=>HostBox(n)+" scale="+Get(n,"surfaceScale")+" capacity="+Get(n,"capacity")+" events="+changes;
            var actual=display.Bounds;var h=(nint)Get(n,"handle");var dpi=WindowDpi(h);double s=dpi/96d;
            var frame=(FrameworkElement)Get(n,"frame");
            var water=(FrameworkElement)Get(n,"water");
            var content=(FrameworkElement)Get(n,"content");
            var body=(Border)Get(n,"page");
            void Flag(string key,bool v)=>n.GetType().GetField(key,Access)!.SetValue(n,v);
            void Draw(){Call(n,"Draw",false,false);n.UpdateLayout();}
            void Check(bool success,string tag){
                if(success)Log("OK "+dpi+" "+tag);
                else{failures++;Log("FAIL "+dpi+" "+tag);}
            }
            void View(string name)=>Call(n,"Open",Enum.Parse(assembly.GetType("Island.View")!,name));
            Call(n,"Agent",agent);
            foreach(var (width,height) in new[]{(870,518),(620,461),(480,732),(395,344),(1130,362),(769,577)}){
                int w=(int)Math.Round(width*s);int heightPx=(int)Math.Round(height*s);
                var region=new Bounds(actual.Left+(actual.Width-w)/2,actual.Top,w,heightPx);
                string label=$"target {width}x{height} ";
                Call(logic,"Clear");Pref("Floating",true);
                Call(n,"Collapse");Flag("peek",true);Draw();
                if(setViewport==null){
                    SetWindowPos(h,0,region.X,region.Y,region.Width,region.Height,0x214);
                }else setViewport.Invoke(n,new object[]{region,region,dpi});
                string initial=Details();
                await RenderTurn(n,65);Draw();
                var rect=HostBox(n);
                Log($"VIEW {region} applied {initial} settled {Details()}");
                Check(region.Contains(rect)&&rect.Top==region.Top&&Math.Abs(rect.Left+rect.Right-region.Left-region.Right)<=2,label+"HWND within available screen");
                foreach(bool capsule in new[]{true,false}){
                    Pref("Floating",capsule);Draw();
                    var third=Region(water,"Third");
                    Point center=water.TranslatePoint(Middle(third),n);
                    var right=water.PointToScreen(new Point(third.Right,third.Top+third.Height/2));
                    if(third.IsEmpty)throw new Exception("Missing preview droplet");
                    var outside=water.TranslatePoint(new Point(third.Right+6,third.Top+third.Height/2),n);
                    bool Hit(Point p)=>(bool)Call(n,"OverInteractiveArea",p)!;
                    var mid=frame.PointToScreen(new Point(frame.ActualWidth/2,0));
                    Check(right.X<=region.Right&&right.X<rect.Right&&Math.Abs(mid.X-region.Left-region.Width*.5)<=1.1,
                        label+"preview "+capsule+" covers three drops and stays centered");
                    Check(Hit(center)&&!Hit(outside),label+"drop hit uses transformed coordinates "+capsule);
                    var p0=frame.TranslatePoint(new Point(frame.ActualWidth/2,1),n);
                    Check((bool)Call(n,"InTopZone",p0)! == capsule,label+"top edge routing "+capsule);
                }
                Pref("Floating",true);Call(n,"Collapse");
                Call(main,"ReceiveMessage","微信 · 显示测试",string.Join("\n",Enumerable.Repeat("多屏演示",50)));
                foreach(string tab in new[]{"Settings","Messages","Home","History","Tools","Shelf","QuietHours","Location","Wellness"}){
                    View(tab);Draw();
                    Check(((Border)Get(n,"notices")).Child is ScrollViewer{ViewportHeight:>=39},label+tab+" message displayed");
                    var nav=(FrameworkElement)Get(n,"navigationRail");
                    var bottom=frame.PointToScreen(new Point(frame.ActualWidth/2,frame.Clip.Bounds.Bottom));
                    var navBottom=nav.PointToScreen(new Point(nav.ActualWidth*.5,nav.ActualHeight));
                    var navPoint=nav.TranslatePoint(new Point(nav.ActualWidth*.5,nav.ActualHeight*.5),n);
                    var visible=(bool)Call(n,"OverInteractiveArea",navPoint)!;
                    var current=HostBox(n);
                    Check(bottom.Y<=Math.Min(current.Bottom,region.Bottom)+.5&&navBottom.Y<bottom.Y+1&&visible,
                        label+tab+" navigation visible, bottom="+bottom.Y.ToString("F1")+" limit="+region.Bottom);
                    Check(content.ActualWidth<=frame.ActualWidth+1&&body.ActualWidth>=352,label+tab+" body width");
                    if(tab=="Settings"&&height<520){
                        var footer=Nodes(body).OfType<TextBlock>().First(t=>t.Text.Contains("本屏缩放"));
                        var scroll=Nodes(body).OfType<ScrollViewer>().FirstOrDefault(q=>q.IsAncestorOf(footer)&&q.ScrollableHeight>0);
                        if(scroll!=null){
                            scroll.ScrollToBottom();await RenderTurn(n,55);
                            var tip=footer.TranslatePoint(new Point(2,footer.ActualHeight*.5),n);
                            Check((bool)Call(n,"OverInteractiveArea",tip)!&&scroll.VerticalOffset>0,label+"last setting accessible");
                        }
                    }
                }
                Call(logic,"Clear");Call(n,"Collapse");Draw();
            }
            Call(n,"AlignWindow");await RenderTurn(n);
            Check(Math.Abs(HostBox(n).Width-718*s)<2.1,"restored design bounds on native display");
        }
        Yes(failures==0,"adaptive surface failures="+failures);
    }
}
