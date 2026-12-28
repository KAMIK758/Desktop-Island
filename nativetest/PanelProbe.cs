using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    // Only test-window dependency properties are driven. No global mouse movement,
    // keyboard injection, screen capture, reading contacts or launching chat apps.
    static void PointerState(Button b,DependencyProperty state,bool value){
        var key=(DependencyPropertyKey)state.OwnerType.GetField(state.Name+"PropertyKey",BindingFlags.NonPublic|BindingFlags.Static)!.GetValue(null)!;
        b.SetValue(key,value);
        b.UpdateLayout();
    }
    static byte[] CardPixels(Button b){
        int w=(int)Math.Ceiling(b.ActualWidth*2),h=(int)Math.Ceiling(b.ActualHeight*2);
        var image=new RenderTargetBitmap(w,h,192,192,PixelFormats.Pbgra32);
        var canvas=new DrawingVisual();
        using(var dc=canvas.RenderOpen()){
            var parent=(Visual)Window.GetWindow(b).Content;
            dc.DrawRectangle(new VisualBrush(parent){Stretch=Stretch.Fill,ViewboxUnits=BrushMappingMode.Absolute,
                Viewbox=b.TransformToAncestor(parent).TransformBounds(new Rect(b.RenderSize))},null,new Rect(b.RenderSize));
        }
        image.Render(canvas);
        var data=new byte[w*h*4];image.CopyPixels(data,w*4,0);
        return data;
    }
    static async Task PanelProbe(Window main,Assembly assembly,bool floating){
        await Task.Delay(350);
        var peers=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        // Resolve the compiled theme from the exact release assembly under test.
        foreach(var target in peers){
            target.Resources.MergedDictionaries.Clear();
            target.Resources.MergedDictionaries.Add(new ResourceDictionary{
                Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
        }
        var prefs=Get(main,"prefs");
        var logic=Get(main,"logic");
        void Pref(string name,object value)=>prefs.GetType().GetProperty(name)!.SetValue(prefs,value);
        void Put(Window n,string key,object value)=>n.GetType().GetField(key,Access)!.SetValue(n,value);
        var failed=new List<string>();
        void Expect(bool yes,string label){Log((yes?"OK ":"FAIL ")+label);if(!yes)failed.Add(label);}
        Pref("MessagesEnabled",true);Pref("Body",true);Pref("Floating",floating);
        Log(floating?"Floating capsule":"Waterfall");
        await (Task)Call(main,"LoadApps")!;
        foreach(var n in peers){
            var shell=(Grid)Get(n,"shell");
            var surface=(Grid)Get(n,"surface");
            var notices=(Border)Get(n,"notices");
            var dpi=(int)Math.Round(VisualTreeHelper.GetDpi(n).PixelsPerInchX);
            var id="dpi="+dpi+" ";
            string Shape()=>Get(n,"shape").ToString()!;
            bool Expanded()=>Shape()=="Panel"&&(bool)Get(n,"opened");
            void Draw(){Call(n,"Draw",false,false);n.UpdateLayout();}
            void Clear(){Call(logic,"Clear");Call(n,"Collapse");Draw();}
            void Cross(bool inside){
                // Allow a routed event on this transparent diagnostic window only.
                n.Opacity=.00001;
                try{surface.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){
                    RoutedEvent=inside?Mouse.MouseEnterEvent:Mouse.MouseLeaveEvent,Source=surface});}
                finally{n.Opacity=0;}
            }
            void Click(){
                shell.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
                    RoutedEvent=UIElement.MouseLeftButtonDownEvent,Source=shell});
                Draw();Cross(true);
            }
            void Message(string kind)=>Call(main,"ReceiveMessage",kind+" · 有新消息",kind=="微信"?"":"示例联系人发来的测试消息");
            var screen=(System.Windows.Forms.Screen)Get(n,"display");
            var cursor=System.Windows.Forms.Cursor.Position;
            // Put the invisible fixture well away from the user's pointer on its own display.
            int left=cursor.X>screen.Bounds.Left+screen.Bounds.Width/2?screen.Bounds.Left+5:screen.Bounds.Right-(int)Math.Ceiling(n.Width*dpi/96d)-5;
            SetWindowPos((nint)Get(n,"handle"),1,left,screen.Bounds.Top,0,0,0x11);
            await Task.Delay(70);
            Clear();
            object New(string type,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+type)!,values)!;
            Call(n,"Agent",New("CodexState",true,"本周剩余 86%","","暂无任务",Array.Empty<string>(),true));
            Call(n,"Music",New("MediaInfo","远山来信","示例歌手",true,TimeSpan.FromSeconds(93),TimeSpan.FromSeconds(228),true,true,true,null));
            Message("微信");Put(n,"peek",true);Draw();
            var solo=Nodes(notices).OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="打开微信");
            PointerState(solo,UIElement.IsMouseOverProperty,true);
            Image(n,shell,$"single-{dpi}",false);
            PointerState(solo,UIElement.IsMouseOverProperty,false);
            Put(n,"peek",false);Message("QQ");
            foreach(var state in new[]{"Alerts","Peek","Panel"}){
                if(state=="Peek")Put(n,"peek",true);
                if(state=="Panel")Click();
                Draw();
                Expect(Shape()==state,id+state+" reachable");
                foreach(var app in new[]{"微信","QQ"}){
                    var b=Nodes(notices).OfType<Button>().Single(x=>AutomationProperties.GetName(x)=="打开"+app);
                    var alias=app=="微信"?"wechat":"qq";
                    var label=id+state+" "+alias;
                    var size=b.RenderSize;
                    var origin=b.TranslatePoint(new Point(),n);
                    bool Hit(double x,double y){
                        var at=n.InputHitTest(new Point(origin.X+x,origin.Y+y)) as DependencyObject;
                        return at!=null&&(at==b||b.IsAncestorOf(at));
                    }
                    var hits=new List<byte>();
                    for(double y=.5;y<size.Height;y++)
                        for(double x=.5;x<size.Width;x++)hits.Add(Hit(x,y)?(byte)1:(byte)0);
                    var file=$"{dpi}-{state}-{alias}";
                    File.WriteAllBytes(Path.Combine(root,file+".map"),hits.ToArray());
                    Log($"Rect {file} {origin.X:F2} {origin.Y:F2} {size.Width:F2} {size.Height:F2} hits={hits.Sum(p=>(int)p)}");
                    Expect(Math.Abs(size.Width-(state=="Panel"?352:330))<=1&&
                        new[]{1d,17d,50d,size.Width/2,size.Width-50,size.Width-1}.All(x=>Hit(x,size.Height/2)),label+" full row incl blank area");
                    var rest=CardPixels(b);
                    PointerState(b,UIElement.IsMouseOverProperty,true);
                    var over=CardPixels(b);
                    if(state=="Peek"&&alias=="wechat")Image(n,shell,$"hover-{dpi}",false);
                    PointerState(b,Button.IsPressedProperty,true);
                    var down=CardPixels(b);
                    Expect(rest.SequenceEqual(over),label+" hover changes zero pixels");
                    Expect(rest.SequenceEqual(down),label+" pressed changes zero pixels");
                    Expect(size==b.RenderSize&&b.IsEnabled&&Hit(size.Width-2,size.Height/2),label+" press leaves target intact");
                    PointerState(b,Button.IsPressedProperty,false);
                    PointerState(b,UIElement.IsMouseOverProperty,false);
                }
            }
            var ordinary=Nodes((DependencyObject)Get(n,"page")).OfType<Button>().First(b=>AutomationProperties.GetName(b)=="设置");
            var before=CardPixels(ordinary);
            PointerState(ordinary,UIElement.IsMouseOverProperty,true);
            Expect(!before.SequenceEqual(CardPixels(ordinary)),id+" ordinary button still shows hover feedback");
            PointerState(ordinary,UIElement.IsMouseOverProperty,false);
            var wechat=Nodes(notices).OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="打开微信");
            wechat.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Right){
                RoutedEvent=Mouse.PreviewMouseDownEvent,Source=wechat});
            Draw();
            var targets=Nodes(notices).OfType<Button>().Select(AutomationProperties.GetName).ToArray();
            Expect(!targets.Contains("打开微信")&&targets.Contains("打开QQ")&&Expanded(),id+" right click dismisses only selected chat");
            Clear();
            Put(n,"peek",true);Draw();Cross(false);
            await Task.Delay(340);
            Expect(Shape()=="Compact",id+" preview still retracts promptly");
            Clear();Click();
            Expect(Expanded(),id+" click opens the panel");
            await Task.Delay(1600);
            Expect(Expanded(),id+" stationary inside does not start a timer");
            Cross(false);await Task.Delay(950);Cross(true);await Task.Delay(720);
            Expect(Expanded(),id+" re-entry disarms previous exit");
            var watch=Stopwatch.StartNew();Cross(false);
            await Task.Delay(515);
            Cross(false); // Repeated outside samples must never extend the deadline.
            Message("微信");
            await Task.Delay(820);
            Expect(Expanded(),id+" stays open until the full delay after a fresh exit");
            while(Expanded()&&watch.ElapsedMilliseconds<1920)await Task.Delay(7);
            Expect(!Expanded()&&watch.ElapsedMilliseconds is >=1490 and <1870,id+" auto-close elapsed ms="+watch.ElapsedMilliseconds);
            Expect(Shape()=="Alerts"&&Nodes(notices).OfType<Button>().Any(x=>AutomationProperties.GetName(x)=="打开微信"),
                id+" incoming notice survives panel collapse");
            Clear();Click();Cross(false);await Task.Delay(425);
            Call(n,"Collapse");Click();await Task.Delay(1200);
            Expect(Expanded(),id+" old timer cannot close a reopened panel");
            Put(n,"scrubbing",true);Cross(false);await Task.Delay(1600);
            Expect(Expanded(),id+" playback drag protected");
            Put(n,"scrubbing",false);Cross(true);Cross(false);
            Put(n,"modal",true);await Task.Delay(1600);
            Expect(Expanded(),id+" dialog protected at deadline");
            Put(n,"modal",false);Cross(true);Cross(false);
            Put(n,"receivingDrop",true);await Task.Delay(1620);
            Expect(Expanded(),id+" file drop protected at deadline");
            Put(n,"receivingDrop",false);Cross(true);
            var settings=Nodes((DependencyObject)Get(n,"page")).OfType<Button>().First(b=>AutomationProperties.GetName(b)=="设置");
            settings.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));Draw();
            var second=Stopwatch.StartNew();Cross(false);
            while(Expanded()&&second.ElapsedMilliseconds<1920)await Task.Delay(7);
            Expect(!Expanded()&&Shape()=="Compact"&&second.ElapsedMilliseconds is >=1490 and <1870,
                id+" settings auto-close elapsed ms="+second.ElapsedMilliseconds);
            Clear();Click();Cross(false);
            Put(n,"dragging",true);await Task.Delay(1620);
            Expect(Expanded(),id+" outgoing file drag protected at deadline");
            Put(n,"dragging",false);Cross(true);
            // Exercise the native per-DPI outline, including fractional scale, with
            // no artificial mouse moves. Out-of-bounds pixels must stay outside.
            var frame=(Grid)Get(n,"frame");
            var inside=n.PointToScreen(new Point(n.Width*.5,42));
            var outside=n.PointToScreen(new Point(n.Width*.5,shell.ActualHeight+28));
            bool Contains(Point pos)=>(bool)Call(n,"OnIsland",n.PointFromScreen(pos))!;
            Expect(frame.IsHitTestVisible&&Contains(inside)&&!Contains(outside),id+" physical inside and beyond-bottom hit tests");
            // The window is transparent and positioned on the far side of the
            // monitor. Let the actual pointer polling path detect a missed leave.
            if(!(bool)Call(n,"OnIsland",n.PointFromScreen(new Point(System.Windows.Forms.Cursor.Position.X,System.Windows.Forms.Cursor.Position.Y)))!){
                n.Opacity=.00001;Call(main,"UpdateEdgeWatch");
                if(n!=main){main.Opacity=.00001;Call(main,"UpdateEdgeWatch");}
                var missed=Stopwatch.StartNew();
                while(Expanded()&&missed.ElapsedMilliseconds<1980)await Task.Delay(8);
                n.Opacity=0;main.Opacity=0;
                Expect(!Expanded()&&missed.ElapsedMilliseconds is >=1490 and <1950,id+" missed leave via live pointer check ms="+missed.ElapsedMilliseconds);
            }else throw new InvalidOperationException("Test window overlaps the real pointer. Please rerun.");
            Clear();
        }
        if(failed.Count>0)throw new InvalidOperationException(failed.Count+" failures. First: "+failed[0]);
    }
}
