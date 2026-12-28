using System;
using System.Linq;
using System.Collections.Generic;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Forms=System.Windows.Forms;
using Bounds=System.Drawing.Rectangle;

static partial class Integration
{
    [StructLayout(LayoutKind.Sequential)]
    struct HostRect {public int Left,Top,Right,Bottom;}
    [DllImport("user32",EntryPoint="GetWindowRect")]
    static extern bool ReadHostRect(nint h,out HostRect r);
    [DllImport("user32",EntryPoint="GetDpiForWindow")]
    static extern uint WindowDpi(nint h);
    static Bounds HostBox(Window n){
        if(!ReadHostRect((nint)Get(n,"handle"),out var r))throw new Exception("Missing HWND");
        return Bounds.FromLTRB(r.Left,r.Top,r.Right,r.Bottom);
    }
    static Window[] CurrentWindows(Window n)=>((System.Collections.IEnumerable)Get(n,"members")).Cast<Window>().ToArray();
    static async Task RenderTurn(Window w,int ms=80){
        await Task.Delay(ms);
        await w.Dispatcher.InvokeAsync(()=>w.UpdateLayout(),DispatcherPriority.ContextIdle);
    }
    // Only transparent, non-activating test HWNDs are touched. No changes to system display settings.
    static async Task MonitorCheck(Window main,Assembly assembly,string mode){
        await RenderTurn(main,250);
        var peers=CurrentWindows(main);
        bool Isolated(Window w)=>w.Opacity==0&&(nint)Get(w,"handle")!=GetForegroundWindow()&&(GetEx((nint)Get(w,"handle"),-20)&0x08000000)!=0;
        foreach(var w in peers)Log($"Fixture opacity={w.Opacity} active={w.IsActive} isolated={Isolated(w)}");
        Yes(peers.All(Isolated),"isolated fixtures");
        foreach(var win in peers){
            win.Resources.MergedDictionaries.Clear();
            win.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
        }
        if(mode=="--monitor-mixed"){await MonitorLife(main,assembly,true,true,72);return;}
        if(mode is "--monitor-hybrid" or "--monitor-compact"){await MonitorLife(main,assembly,mode=="--monitor-hybrid",true);return;}
        if(mode=="--monitor-inflight"){await MonitorRetarget(main,peers,assembly);return;}
        if(mode=="--monitor-reading"){await MonitorReading(main,peers,assembly);return;}
        if(mode=="--monitor-lists"){await MonitorLists(main,peers,assembly);return;}
        if(mode=="--monitor-stack"){await MonitorStack(main,peers,assembly);return;}
        if(mode=="--monitor-scroll"){await MonitorScroll(main,peers,assembly);return;}
        if(mode=="--monitor-handoff"){await MonitorHandoff(main,peers,assembly);return;}
        if(mode is "--monitor-life" or "--monitor-endurance"){await MonitorLife(main,assembly,mode=="--monitor-endurance");return;}
        if(mode=="--monitor-controls"){await MonitorControls(main,peers,assembly);return;}
        if(mode=="--monitor-pixels"){await MonitorPixels(main,assembly);return;}
        if(mode=="--monitor-geometry"){MonitorGeometry(main);return;}
        if(mode=="--monitor-fit"){await MonitorFit(main,peers,assembly);return;}
        if(mode=="--monitor-roster"){await MonitorRoster(main,peers,assembly);return;}
        if(mode=="--monitor-dpi"){await CrossMonitorDpi(main,peers,assembly);return;}
        if(mode!="--monitor-recovery")throw new ArgumentException(mode);
        int failures=0;
        void Check(bool ok,string s){
            if(!ok){Log("FAIL "+s);failures++;}
            else Log("OK "+s);
        }
        foreach(var n in peers){
            var screen=(Forms.Screen)Get(n,"display");
            var handle=(nint)Get(n,"handle");
            var original=HostBox(n);
            var dpi=WindowDpi(handle);
            string id=$"{screen.DeviceName} {dpi} ";
            Log($"BEFORE {id} {screen.Bounds} work={screen.WorkingArea} window={original} visual={VisualTreeHelper.GetDpi(n).PixelsPerInchX}");
            Call(n,"Open",Enum.Parse(assembly.GetType("Island.View")!,"Settings"));
            Call(n,"Draw",false,false);
            await RenderTurn(n);
            var page=(Border)Get(n,"page");
            var old=page.Child;
            for(int i=0;i<4;i++)Call(main,"SyncDisplays",true);
            await RenderTurn(n);
            Check(ReferenceEquals(old,page.Child),id+"stable topology preserves settings controls on redundant broadcasts");
            var b=screen.Bounds;
            bool Aligned(Bounds box)=>Math.Abs(box.Left+box.Right-b.Left-b.Right)<=2&&box.Top==b.Top;
            Check(Aligned(original),id+"starts centered");
            Yes(SetWindowPos(handle,0,original.Left+53,original.Top+21,0,0,0x15),id+"offset a test window without activation");
            Call(main,"SyncDisplays",false);await RenderTurn(n,125);
            var after=HostBox(n);
            Log($"OFFSET {after}");
            Check(Aligned(after),id+"unchanged topology repairs a displaced window");
            Call(n,"AlignWindow");await RenderTurn(n);
            Yes(SetWindowPos(handle,0,original.Left+48,original.Top,original.Width-96,original.Height-57,0x14),id+"imitate stale size on transition");
            await RenderTurn(n,70);
            Log($"SHRUNK {HostBox(n)} visual={n.ActualWidth:F2}x{n.ActualHeight:F2} logical={n.Width:F2}x{n.Height:F2}");
            Call(main,"SyncDisplays",false);await RenderTurn(n,150);
            var fixedBox=HostBox(n);
            Log($"RESTORED {fixedBox} visual={n.ActualWidth:F2}x{n.ActualHeight:F2}");
            Check(Aligned(fixedBox)&&Math.Abs(fixedBox.Width-original.Width)<=1&&Math.Abs(fixedBox.Height-original.Height)<=1,
                id+"stale source rectangle repaired without a monitor name change");
            Check(Math.Abs(n.ActualWidth-original.Width*96d/dpi)<1.1&&Math.Abs(n.ActualHeight-original.Height*96d/dpi)<1.1,
                id+"WPF viewport returns to nominal");
            Check(Get(n,"view").ToString()=="Settings"&&(bool)Get(n,"opened")&&
                Isolated(n)&&WindowDpi(handle)==dpi,id+"open view and DPI kept");
            Call(n,"Collapse");
        }
        Yes(failures==0,"self healing display placement failures="+failures);
    }
    static async Task CrossMonitorDpi(Window main,Window[] peers,Assembly assembly){
        var screens=peers.Select(n=>(Forms.Screen)Get(n,"display")).ToArray();
        var original=screens[0];
        int changed=0,checkedLayouts=0,mismatch=0;
        var displayField=main.GetType().GetField("display",Access)!;
        var dpiChanged=new List<int>();
        main.DpiChanged+=(_,e)=>dpiChanged.Add((int)e.NewDpi.PixelsPerInchX);
        Call(main,"Open",Enum.Parse(assembly.GetType("Island.View")!,"Settings"));
        Call(main,"Draw",false,false);
        await RenderTurn(main);
        var page=(Border)Get(main,"page");
        var identity=page.Child;
        var handle=(nint)Get(main,"handle");
        void AssertBox(Forms.Screen target){
            var dpi=WindowDpi(handle);var scale=dpi/96d;
            var box=HostBox(main);var b=target.Bounds;
            var visual=VisualTreeHelper.GetDpi(main);
            var frame=(FrameworkElement)Get(main,"frame");
            var ink=frame.Clip.Bounds;
            var center=frame.PointToScreen(new Point(ink.Left+ink.Width/2,0));
            bool good=Forms.Screen.FromHandle(handle).DeviceName==target.DeviceName&&
                Math.Abs(box.Left+box.Right-b.Left-b.Right)<=2&&box.Top==b.Top&&
                Math.Abs(visual.PixelsPerInchX-dpi)<.2&&
                Math.Abs(center.X-b.Left-b.Width/2d)<=1&&Math.Abs(center.Y-b.Top)<=1&&
                Math.Abs(main.ActualWidth*scale-box.Width)<1.2;
            var label=Nodes(page).OfType<TextBlock>().FirstOrDefault(t=>t.Text.Contains("本屏缩放"))?.Text??"";
            if(!good||!label.Contains(scale.ToString("P0"))){
                mismatch++;Log($"FAIL destination={target.DeviceName} dpi={dpi} box={box} visual={visual.PixelsPerInchX} center={center} label={label}");
            }
            checkedLayouts++;
        }
        void Place(Forms.Screen screen){
            displayField.SetValue(main,screen);
            Call(main,"AlignWindow");
        }
        for(int round=0;round<4;round++){
            foreach(var screen in screens.Skip(1).Append(original)){
                uint old=WindowDpi(handle);
                Place(screen);await RenderTurn(main,115);
                if(WindowDpi(handle)!=old)changed++;
                AssertBox(screen);
                Yes(ReferenceEquals(identity,page.Child),"DPI migration retains page and controls");
            }
        }
        // Several changes before the dispatcher catches up.
        foreach(int length in new[]{5,8,13,16}){
            var target=original;
            for(int t=0;t<length;t++)Place(target=screens[t%screens.Length]);
            await RenderTurn(main,190);
            AssertBox(target);
        }
        Place(original);await RenderTurn(main);
        Log($"DPI layers={checkedLayouts} changed={changed} events={dpiChanged.Count} different={dpiChanged.Distinct().Count()} mismatch={mismatch}");
        Yes(screens.Length<2||peers.Select(x=>WindowDpi((nint)Get(x,"handle"))).Distinct().Count()==1||changed>=4,"actual WPF mixed-DPI transitions");
        Yes(!peers.Any(n=>(nint)Get(n,"handle")==GetForegroundWindow()),"DPI changes do not claim foreground");
        Yes(mismatch==0,"DPI, center and live settings label agree after every crossing");
    }
}
