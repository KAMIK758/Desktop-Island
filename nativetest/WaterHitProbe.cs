using System;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using Forms=System.Windows.Forms;

static partial class Integration
{
    [DllImport("user32.dll",CharSet=CharSet.Unicode)]
    static extern bool EnumDisplaySettings(string device,int mode,IntPtr info);
    static int RefreshRate(Forms.Screen screen){
        IntPtr data=Marshal.AllocHGlobal(220);
        try{
            Marshal.Copy(new byte[220],0,data,220);
            Marshal.WriteInt16(data,68,220);
            return EnumDisplaySettings(screen.DeviceName,-1,data)?Marshal.ReadInt32(data,184):0;
        }finally{Marshal.FreeHGlobal(data);}
    }
    // Expose a short test preview, check which HWND is actually hit by Windows.
    // No cursor moves, input injection, capture or device commands.
    static async Task WaterHitProbe(Window main,Assembly assembly){
        await Task.Delay(190);
        var peers=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        object New(string name,params object[] args)=>Activator.CreateInstance(assembly.GetType("Island."+name,true)!,args)!;
        var prefs=Get(main,"prefs");
        var state=New("PrivacyState",New("CaptureGroup",4,0,0,false),New("CaptureGroup",2,0,0,false));
        Call(main,"SetPrivacy",state,false);
        foreach(var n in peers){
            var water=Get(n,"water");
            var screen=(Forms.Screen)Get(n,"display");
            int dpi=(int)VisualTreeHelper.GetDpi(n).PixelsPerInchX;
            Log($"Actual mode DPI {dpi} reported refresh {RefreshRate(screen)} Hz");
            n.Resources.MergedDictionaries.Clear();
            n.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
            var handle=(nint)Get(n,"handle");
            bool Owns(Point p){
                // The droplets live in the viewport's coordinate system, not
                // the outer HWND when a narrow monitor reduces the surface.
                var px=((FrameworkElement)water).PointToScreen(p);
                return WindowFromPoint(new System.Drawing.Point((int)Math.Round(px.X),(int)Math.Round(px.Y)))==handle;
            }
            try{
                foreach(bool constrained in new[]{false,true})
                foreach(bool floating in new[]{true,false}){
                    if(constrained){
                        var actual=screen.Bounds;
                        int width=(int)Math.Round(526*dpi/96d);
                        var region=new System.Drawing.Rectangle(actual.Left+(actual.Width-width)/2,actual.Top,width,actual.Height);
                        Call(n,"ApplyViewport",region,region,(uint)dpi);
                        await Task.Delay(68);
                    }
                    prefs.GetType().GetProperty("Floating")!.SetValue(prefs,floating);
                    n.GetType().GetField("peek",Access)!.SetValue(n,true);
                    Call(n,"Draw",false,false);n.UpdateLayout();
                    n.Topmost=true;n.Opacity=1;
                    SetWindowPos(handle,-1,0,0,0,0,0x13);
                    await Task.Delay(135);
                    var a=Region(water,"Near");var b=Region(water,"Far");
                    var id=$"Windows native {dpi} capsule={floating} constrained={constrained} ";
                    Yes(!a.IsEmpty&&!b.IsEmpty&&Owns(Middle(a))&&Owns(Middle(b)),id+"both controls reachable");
                    Yes(Owns(Middle(a)+new Vector(0,16))&&Owns(Middle(b)+new Vector(16,0)),id+"outer padding clickable");
                    Yes(Owns(new Point(a.Left-4,Middle(a).Y))&&Owns(new Point((a.Right+b.Left)*.5,Middle(a).Y)),id+"hover bridge in both gaps");
                    Yes(!Owns(new Point(b.Right+5,Middle(b).Y))&&!Owns(new Point(b.Left+1,b.Top+1)),id+"bare desktop is not captured");
                    var location=state.GetType().GetProperty("LocationActive",Access)!;
                    location.SetValue(state,true);Call(main,"SetPrivacy",state,false);n.UpdateLayout();
                    await Task.Delay(95);
                    var c=Region(water,"Third");
                    Yes(!c.IsEmpty&&c.Size==a.Size&&c.Size==b.Size&&Owns(Middle(c))&&Owns(Middle(c)+new Vector(17,0))&&
                        Owns(Middle(c)+new Vector(0,17))&&Owns(Middle(c)-new Vector(0,17)),id+"equal location footprint including new margin");
                    Yes(Owns(new Point((b.Right+c.Left)*.5,Middle(c).Y)),id+"camera to location bridge");
                    Yes(!Owns(new Point(c.Right+3,Middle(c).Y))&&!Owns(new Point(c.Right-1,c.Top+1)),
                        id+"clear outside new droplet and its corners");
                    Yes(Region(water,"Near")==a&&Region(water,"Far")==b,id+"original controls stay in place");
                    location.SetValue(state,false);Call(main,"SetPrivacy",state,false);
                    await Task.Delay(99);
                    Yes(!Owns(Middle(c))&&!Owns(new Point(b.Right+5,Middle(b).Y)),id+"no stale window hit after departure");
                    n.Opacity=0;
                }
            }finally{n.Opacity=0;n.Topmost=false;Call(n,"AlignWindow");}
        }
    }
}
