using System;
using System.Reflection;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using Bounds=System.Drawing.Rectangle;
using Pixel=System.Drawing.Point;

static partial class Integration
{
    // All hit messages are in-process calls to the fixture's handler. Never
    // reposition the user's pointer or send a real key, click or wheel event.
    static async Task MonitorControls(Window main,Window[] peers,Assembly a){
        object New(string type,params object?[] args)=>Activator.CreateInstance(a.GetType("Island."+type,true)!,args)!;
        var prefs=Get(main,"prefs");
        var failures=0;
        void Check(bool yes,string label){
            if(!yes){failures++;Log("FAIL "+label);}
            else Log("OK "+label);
        }
        var song=New("MediaInfo","远方","试播",true,TimeSpan.FromSeconds(9),TimeSpan.FromSeconds(160),true,true,true,null);
        var state=New("PrivacyState",New("CaptureGroup",4,0,0,true),New("CaptureGroup",2,0,0,true));
        state.GetType().GetProperty("LocationActive",Access)!.SetValue(state,true);
        Call(main,"SetPrivacy",state,false);
        prefs.GetType().GetProperty("Floating")!.SetValue(prefs,true);
        var reporter=main.GetType().GetMethod("LiveScreens",BindingFlags.Static|BindingFlags.NonPublic)!;
        var fresh=(Forms.Screen[])reporter.Invoke(null,null)!;
        Call(main,"ApplyDisplays",(object)fresh);
        Check(CurrentWindows(main).All(w=>fresh.Any(s=>ReferenceEquals(s,Get(w,"display")))),"adopt fresh observations when a display name is reused");
        foreach(var n in peers){
            var host=(nint)Get(n,"handle");
            var d=(Forms.Screen)Get(n,"display");var actual=d.Bounds;var dpi=WindowDpi(host);
            var t=n.GetType();
            var frame=(FrameworkElement)Get(n,"frame");
            var water=(FrameworkElement)Get(n,"water");
            var edge=(FrameworkElement)Get(n,"edgeBridge");
            var drop=(FrameworkElement)Get(n,"dropBridge");
            void Flag(string key,object value)=>t.GetField(key,Access)!.SetValue(n,value);
            void Draw(){Call(n,"Draw",false,false);n.UpdateLayout();}
            void At(string name)=>Call(n,"Open",Enum.Parse(a.GetType("Island.View")!,name));
            void Viewport(int width,int height){
                int ww=(int)Math.Round(width*dpi/96d),hh=(int)Math.Round(height*dpi/96d);
                var region=new Bounds(actual.Left+(actual.Width-ww)/2,actual.Top,ww,hh);
                Call(n,"ApplyViewport",region,region,dpi);
            }
            Pixel PointAt(FrameworkElement target,double x,double y){
                var p=target.PointToScreen(new Point(x,y));
                return new Pixel((int)Math.Round(p.X),(int)Math.Round(p.Y));
            }
            bool Hit(Pixel pt,int msg=0x84,int wheel=0){
                var packed=(nint)((pt.X&65535)|((pt.Y&65535)<<16));
                object[] args={host,msg,(nint)(wheel<<16),packed,false};
                var result=(nint)t.GetMethod("WndProc",Access)!.Invoke(n,args)!;
                return msg==0x84?(!(bool)args[4]||result!=-1):(bool)args[4];
            }
            var x=actual.Left+actual.Width/2;
            var top=new Pixel(x,actual.Top);
            var text="本地输入示例";
            At("Location");Draw();
            var body=(Border)Get(n,"page");
            var input=Nodes(body).OfType<TextBox>().First();
            input.Text=text;input.Select(1,3);
            foreach(var (w,h) in new[]{(485,380),(930,612),(736,431),(329,514),(860,580)}){
                Viewport(w,h);
                await RenderTurn(n,64);
                var box=Nodes(body).OfType<TextBox>().First();
                Check(input==box&&box.Text==text&&box.SelectionStart==1&&box.SelectionLength==3,
                    $"{dpi} {w}x{h} textbox and selection retained");
            }
            Call(n,"Collapse");
            foreach(int width in new[]{440,560,720,994}){
                Viewport(width,507);await RenderTurn(n,60);
                Call(n,"Collapse");Flag("media",song);Draw();
                string tag=$"{dpi} {width} ";
                Check((bool)Call(n,"OverEdge",top)!&&!Hit(top),tag+"ordinary gap hovers without swallowing clicks");
                Check(!(bool)Call(n,"OverEdge",new Pixel(x,top.Y-1))!,tag+"negative and upper neighbor excluded");
                var near=frame.Clip.Bounds;
                var below=PointAt(frame,frame.ActualWidth*.5,near.Bottom+4);
                Check(!Hit(below),tag+"no expansion below summary");
                Call(main,"SetDropButton",true);n.UpdateLayout();
                var outX=PointAt(drop,drop.ActualWidth+6,1).X;
                Check(Hit(top)&&!Hit(new Pixel(outX,top.Y)),tag+"top drop bridge correct width");
                Call(main,"SetDropButton",false);n.UpdateLayout();
                Check(!Hit(top),tag+"drop bridge retracts");
                Flag("peek",true);Draw();
                Check(Hit(top)&&!Hit(new Pixel(PointAt(edge,edge.ActualWidth+5,1).X,top.Y)),tag+"peek bridge correct width");
                foreach(string key in new[]{"Near","Far","Third"}){
                    var r=Region(water,key);
                    var m=Middle(r);
                    Check(Hit(PointAt(water,m.X,m.Y))&&Hit(PointAt(water,m.X,m.Y-15)),tag+key+" inner and edge hits");
                }
                var end=Region(water,"Third");
                Check(!Hit(PointAt(water,end.Right+5,end.Top+10)),tag+"right gutter is click through");
                Check(Hit(top,0x20A,-120)&&Get(n,"hoverView").ToString()=="Player",tag+"wheel opens player at physical top");
                Call(n,"Collapse");Flag("peek",true);Draw();
                Check(Hit(top,0x20A,120)&&Get(n,"hoverView").ToString()=="Apps",tag+"wheel opens shortcuts at physical top");
                At("Settings");Draw();
                var nav=(FrameworkElement)Get(n,"navigationRail");
                var last=PointAt(nav,nav.ActualWidth-20,nav.ActualHeight*.5);
                Check(Hit(last)&&(bool)t.GetMethod("PointerOnPanel",Access,null,new[]{typeof(Pixel)},null)!.Invoke(n,new object[]{last})!,
                    tag+"panel auto-collapse recognizes shifted navigation button");
                Call(n,"Collapse");Flag("desktop",Enum.Parse(a.GetType("Island.Desktop")!,"Slim"));Draw();
                Check((bool)Call(n,"OverEdge",top)!&&!Hit(top),tag+"maximized top trigger");
                Flag("desktop",Enum.Parse(a.GetType("Island.Desktop")!,"Full"));Draw();
                Check(!(bool)Call(n,"OverEdge",top)!&&!Hit(top),tag+"fullscreen retains top pass-through");
                Flag("desktop",Enum.Parse(a.GetType("Island.Desktop")!,"Normal"));Draw();
            }
            Call(n,"AlignWindow");await RenderTurn(n);
        }
        // A very wide multi-monitor desktop can exceed the signed 16-bit
        // coordinates carried by WM_NCHITTEST and WM_MOUSEWHEEL.
        var decoder=main.GetType().GetMethod("DesktopPoint",BindingFlags.Static|BindingFlags.NonPublic);
        if(decoder==null)Check(false,"desktop pointer decoder");
        else{
            int count=0,wrong=0;
            foreach(int x in new[]{-80000,-41700,-33000,-30000,-2560,0,32765,44800,129000})
            foreach(int y in new[]{-66800,-33921,-173,0,33120,79000})
            foreach(int offset in new[]{0,42,1111,3839}){
                int px=x+offset,py=y+offset/4;
                var v=(nint)((px&65535)|((py&65535)<<16));
                var got=(Point)decoder.Invoke(null,new object[]{v,new Bounds(x,y,3840,2160)})!;
                if(got.X!=px||got.Y!=py)wrong++;
                count++;
            }
            Check(wrong==0,"packed pointer points correct over "+count+" extreme desktop positions");
        }
        Yes(failures==0,"viewport input failures="+failures);
    }
}
