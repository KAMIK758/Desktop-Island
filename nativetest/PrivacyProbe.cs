using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    static object Member(object x,string key)=>x.GetType().GetProperty(key,Access)!.GetValue(x)!;
    static Rect Region(object x,string key)=>(Rect)Member(x,key);
    static Point Middle(Rect r)=>new(r.Left+r.Width*.5,r.Top+r.Height*.5);
    static void DropImage(Window win,string name){
        win.UpdateLayout();
        var near=Region(Get(win,"water"),"Near");
        var far=Region(Get(win,"water"),"Far");
        var tail=Get(win,"water").GetType().GetProperty("Third",Access)?.GetValue(Get(win,"water")) is Rect r3?r3:Rect.Empty;
        var frame=(Grid)Get(win,"frame");
        var bb=frame.Clip.Bounds;
        double l=Math.Max(0,bb.Left-9),r=Math.Max(Math.Max(near.Right,Math.Max(far.Right,tail.Right)),bb.Right)+9;
        double w=Math.Ceiling(r-l),h=Math.Ceiling(Math.Max(bb.Bottom,near.Bottom)+8);
        var dv=new DrawingVisual();
        using(var c=dv.RenderOpen()){
            var brush=new VisualBrush((Visual)win.Content){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(l,0,w,h)};
            c.DrawRectangle(brush,null,new Rect(0,0,w,h));
        }
        var bmp=new RenderTargetBitmap((int)(w*2),(int)(h*2),192,192,PixelFormats.Pbgra32);
        bmp.Render(dv);
        var file=new PngBitmapEncoder();file.Frames.Add(BitmapFrame.Create(bmp));
        using var f=File.Create(Path.Combine(root,name+".png"));file.Save(f);
    }

    // Real device status only. This entry point cannot request a toggle or open a stream.
    static async Task SensorProbe(Assembly assembly){
        object Static(string type,string method,params object?[] args)=>
            assembly.GetType("Island."+type,true)!.GetMethod(method,BindingFlags.Static|BindingFlags.Public|BindingFlags.NonPublic)!.Invoke(null,args)!;
        await Task.Run(async()=>{
            using var stream=(IDisposable)Activator.CreateInstance(assembly.GetType("Island.CameraActivity",true)!)!;
            Yes((bool)Call(stream,"Start")!,"Media Foundation activity callback registered without opening a camera");
            Log("Sensor monitor ready");
            for(int i=0;i<6;i++){
                var mic=Static("CaptureInputs","Read");
                var cam=Static("CameraDevices","Read");
                Log($"Snapshot {i} mic={mic} camera={cam} activity={Member(stream,"Streaming")} reports={Member(stream,"Reports")}");
                foreach(var group in new[]{mic,cam}){
                    Yes((int)Member(group,"Total")>0&&(int)Member(group,"Failed")==0,"Input endpoints and Camera class readable");
                }
                await Task.Delay(320);
            }
            foreach(var off in new[]{true,false}){
                var cmd=(ProcessStartInfo)Static("CameraDevices","Command",off);
                Yes(cmd.UseShellExecute&&cmd.Verb=="runas"&&cmd.FileName.Equals(Path.Combine(Environment.SystemDirectory,"pnputil.exe"),StringComparison.OrdinalIgnoreCase)&&
                    cmd.ArgumentList.SequenceEqual(new[]{off?"/disable-device":"/enable-device","/class","{ca3e7ab9-b4c3-4ae6-8251-579ef933890f}","/connected"}),
                    "Fixed system command for present Camera class only, not executed "+off);
            }
        });
    }

    // Exercise both visual trees with synthetic occupancy. Never start the system controller.
    static async Task PrivacyProbe(Window main,Assembly assembly){
        await Task.Delay(190);
        var peers=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        Yes(peers.Length==System.Windows.Forms.Screen.AllScreens.Length,"Every display has its own island");
        var prefs=Get(main,"prefs");
        object New(string type,params object[] args)=>Activator.CreateInstance(assembly.GetType("Island."+type,true)!,args)!;
        object Group(int total,bool active=false,int blocked=0,int failed=0)=>New("CaptureGroup",total,blocked,failed,active);
        void Send(object input,object camera,bool animate=false)=>Call(main,"SetPrivacy",New("PrivacyState",input,camera),animate);
        void Set(object instance,string name,object data)=>instance.GetType().GetField(name,Access)!.SetValue(instance,data);
        void Pref(string key,object val)=>prefs.GetType().GetProperty(key)!.SetValue(prefs,val);
        object Id(string type,string s)=>Enum.Parse(assembly.GetType("Island."+type)!,s);
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,2,-6,true));
        var empty=New("CodexState",true,"本周剩余 84%","","暂无任务",Array.Empty<string>(),true);
        var hitCalls=new List<(bool cam,bool disable)>();
        Set(main,"privacyTestRequest",new Action<bool,bool>((cam,disable)=>hitCalls.Add((cam,disable))));
        foreach(var n in peers){
            n.Resources.MergedDictionaries.Clear();
            n.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
            int dpi=(int)Math.Round(VisualTreeHelper.GetDpi(n).PixelsPerInchX);
            var water=Get(n,"water");
            var mic=(Button)Get(water,"mic");var cam=(Button)Get(water,"cam");
            var frame=(Grid)Get(n,"frame");
            Rect Near()=>Region(water,"Near");
            Rect Far()=>Region(water,"Far");
            Rect Mic()=>Region(water,"MicIcon");
            Rect Cam()=>Region(water,"CamIcon");
            bool Hit(Point p)=>(bool)Call(n,"OverInteractiveArea",p)!;
            bool Target(Button b,Point p)=>Hit(p)&&n.InputHitTest(p) is DependencyObject o&&(o==b||b.IsAncestorOf(o));
            void Draw(bool motion=false){Call(n,"Draw",motion,false);n.UpdateLayout();}
            void Peek(bool yes,bool motion=false){Set(n,"peek",yes);Draw(motion);}
            void Click(Button b)=>b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            foreach(bool floating in new[]{true,false}){
                string id=(floating?"capsule":"waterfall")+"-"+dpi;
                Pref("Floating",floating);Call(n,"Collapse");Call(n,"Agent",empty);Peek(false);
                var bare=frame.Clip.Bounds;
                Send(Group(3),Group(2));
                Yes(Near().IsEmpty&&Far().IsEmpty,id+" no idle satellite");
                Send(Group(3,true),Group(2));
                Yes(!Near().IsEmpty&&Near().Width>=28&&Far().IsEmpty&&!Mic().IsEmpty&&Cam().IsEmpty,id+" active mic only");
                var single=Near();
                Yes(Hit(Middle(single))&&!mic.IsHitTestVisible&&!cam.IsHitTestVisible,id+" indicator can open preview without directly toggling");
                DropImage(n,id+"-mic");
                Send(Group(3),Group(2,true));
                Yes(Near()==single&&Mic().IsEmpty&&!Cam().IsEmpty&&Far().IsEmpty,id+" active camera only");
                DropImage(n,id+"-cam");
                Send(Group(3,true),Group(2,true));
                Yes(Near().Left==single.Left&&Near().Top==single.Top&&Near().Height==single.Height&&Near().Right>=single.Right+18,
                    id+" two devices extend only to the right with same top and bottom");
                Yes(Math.Abs(Middle(Mic()).Y-Middle(Cam()).Y)<.1&&Cam().Left-Mic().Right>=4&&Hit(Middle(Cam())),
                    id+" side-by-side icons have space and right-side hover works");
                Yes(Near().Width>single.Width&&Far().IsEmpty&&Near().Contains(Mic())&&Near().Contains(Cam())&&
                    Mic().Right<Cam().Left&&Near().Top>=0,id+" one larger droplet contains both smaller glyphs at the same time");
                Yes(frame.Clip.Bounds==bare&&Near().Right<n.ActualWidth&&Near().Left>bare.Right,id+" center and shell unchanged, detached");
                DropImage(n,id+"-both");
                Peek(true);
                var a=Near();var b=Far();
                Yes(a.Width>=38&&a.Width==b.Width&&b.Left>a.Right&&b.Right+1<n.ActualWidth&&a.Top>0,id+" two round buttons fit");
                Yes(Target(mic,Middle(a))&&Target(cam,Middle(b))&&Target(mic,Middle(a)+new Vector(0,16))&&
                    Target(cam,Middle(b)+new Vector(15,0)),id+" WPF and native hit testing including padding");
                double y=Middle(a).Y;
                Yes(Enumerable.Range((int)frame.Clip.Bounds.Right-10,(int)(b.Right-frame.Clip.Bounds.Right)+9)
                    .All(x=>Hit(new Point(x,y))&&n.InputHitTest(new Point(x,y))!=null),id+" continuous hover path from island to far button");
                Yes(!Hit(new Point(a.Left+1,a.Bottom-1))&&!Hit(new Point(b.Right+4,y))&&!Hit(new Point(b.Left,b.Bottom+4)),id+" rounded edges and empty desktop pass through");
                DropImage(n,id+"-active-preview");
                Send(Group(3),Group(2));n.UpdateLayout();
                Yes(Near()==a&&Far()==b&&mic.IsEnabled&&cam.IsEnabled,id+" preview also available when idle");
                DropImage(n,id+"-preview");
                hitCalls.Clear();Click(mic);Click(cam);
                Yes(hitCalls.SequenceEqual(new[]{(false,true),(true,true)})&&!(bool)Get(n,"opened"),id+" routes two disable requests without entering panel");
                Yes(!(bool)Member(water,"MicCross")&&!(bool)Member(water,"CamCross"),id+" clicking alone never asserts success");
                Send(Group(3,true,3),Group(2,false,2));
                Yes((bool)Member(water,"MicCross")&&(bool)Member(water,"CamCross")&&
                    AutomationProperties.GetName(mic).Contains("取消静音")&&AutomationProperties.GetName(cam).Contains("启用"),id+" two verified red crosses and restore labels");
                DropImage(n,id+"-blocked");
                Send(Group(3,false,3),Group(2,false,2));DropImage(n,id+"-disabled");
                hitCalls.Clear();Click(cam);Click(mic);
                Yes(hitCalls.SequenceEqual(new[]{(true,false),(false,false)}),id+" inverse requests match actual state");
                Send(Group(3,false,1),Group(2,false,1));
                Yes(!(bool)Member(water,"MicCross")&&!(bool)Member(water,"CamCross")&&
                    AutomationProperties.GetName(mic).Contains("部分")&&AutomationProperties.GetName(cam).Contains("部分"),id+" mixed devices do not claim full protection");
                Send(Group(0),Group(1,false,0,1));
                Yes(!mic.IsEnabled&&!cam.IsEnabled&&!(bool)Member(water,"CamCross"),id+" unavailable or unreadable cannot toggle");
                Send(Group(3,true),Group(2,true));
                Call(n,"Open",Id("View","Home"));Draw();
                Yes(Near().IsEmpty&&Far().IsEmpty&&!Hit(Middle(b)),id+" full panel releases the hover targets");
                Call(n,"Collapse");Set(n,"desktop",Id("Desktop","Full"));Draw();
                Yes(Near().IsEmpty&&Far().IsEmpty&&!Hit(Middle(a)),id+" no orphan on fullscreen");
                Set(n,"desktop",Id("Desktop","Normal"));Draw();
                Yes(!Near().IsEmpty&&Far().IsEmpty,id+" returns with live state");
            }
            Pref("Floating",true);Peek(false);Send(Group(3),Group(2));
            if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)continue;
            var sample=new Samples();var w=(FrameworkElement)water;
            var prop=(DependencyProperty)water.GetType().GetField("ProgressProperty",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!.GetValue(null)!;
            var desc=DependencyPropertyDescriptor.FromProperty(prop,water.GetType());
            int ticks=0;bool neck=false;bool overflow=false;
            int escaped=0,overlap=0;
            bool Backed(Rect icon){
                if(icon.IsEmpty)return true;
                bool In(Rect r,Point p){
                    if(r.IsEmpty)return false;
                    double t=r.Height*.5;
                    double dx=p.X-Math.Clamp(p.X,r.Left+t,Math.Max(r.Left+t,r.Right-t));
                    return dx*dx+Math.Pow(p.Y-r.Top-t,2)<(t+.2)*(t+.2);
                }
                var edge=Middle(icon)+new Vector(icon.Width*.5,icon.Height*.34);
                return In(Near(),edge)||In(Far(),edge);
            }
            EventHandler observe=(_,_)=>{sample.Tick();ticks++;neck|=(bool)Member(water,"HasNeck");
                if(!Backed(Mic())||!Backed(Cam()))escaped++;
                if(!Mic().IsEmpty&&!Cam().IsEmpty&&Mic().Right>Cam().Left+.05)overlap++;
                overflow|=Near().Top<-.01||Far().Right>n.ActualWidth+.01||Near().Right>n.ActualWidth+.01;};
            desc.AddValueChanged(w,observe);
            for(int i=0;i<2;i++){
                sample.Start();Send(Group(3,true),Group(2,true),true);await Task.Delay(465);
                sample.Start();Peek(true,true);await Task.Delay(465);
                sample.Start();Peek(false,true);await Task.Delay(465);
                sample.Start();Send(Group(3),Group(2),true);await Task.Delay(465);
            }
            foreach(var pair in new[]{(true,false),(true,true),(false,true),(true,true),(true,false),(false,true),(false,false)}){
                sample.Start();Send(Group(3,pair.Item1),Group(2,pair.Item2),true);await Task.Delay(368);
            }
            desc.RemoveValueChanged(w,observe);
            sample.Report("drops-"+dpi);
            Log($"Moving silhouette: {escaped} escape, {overlap} overlap");
            Yes(escaped==0&&overlap==0,dpi+" symbols stay separated and inside the moving water");
            Yes(neck&&ticks>15&&!overflow,dpi+" live composition shows a fluid neck and no overflow");
            Send(Group(3,true),Group(2,true),true);await Task.Delay(76);
            var old=Near();Peek(true,true);var after=Near();
            Yes(old.IsEmpty||!after.IsEmpty&&Math.Abs(old.Width-after.Width)<1.5,dpi+" rapid reversal preserves instantaneous size");
            await Task.Delay(52);Peek(false,true);await Task.Delay(71);Peek(true,true);await Task.Delay(450);
            Yes(!Far().IsEmpty&&Target(cam,Middle(Far())),dpi+" interrupted animation ends at live controls");
            Peek(false,true);Send(Group(3),Group(2),true);await Task.Delay(500);
            Yes(Near().IsEmpty&&Far().IsEmpty&&!mic.IsHitTestVisible&&!cam.IsHitTestVisible,dpi+" merge finishes and removes hit area");
        }
    }
}
