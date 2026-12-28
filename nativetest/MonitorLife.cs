using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Forms=System.Windows.Forms;

static partial class Integration
{
    [DllImport("user32",EntryPoint="GetGuiResources")]
    static extern uint GuiObjects(nint process,uint kind);

    // Repeatedly attach and retire anonymous windows in this test process
    // only. Never enable a device, query position or change the desktop.
    static async Task MonitorLife(Window main,Assembly a,bool endurance,bool hybrid=false,int rounds=0){
        var original=CurrentWindows(main).Select(w=>(Forms.Screen)Get(w,"display")).ToArray();
        bool mixedPair=original.Length==2&&CurrentWindows(main).Select(w=>WindowDpi((nint)Get(w,"handle"))).Distinct().Count()==2;
        var swapped=original.Reverse().ToArray();
        var retired=new List<WeakReference>();
        var lifetime=Stopwatch.StartNew();
        var process=Process.GetCurrentProcess();
        var leader=(nint)Get(main,"handle");
        var stopwatch=Stopwatch.StartNew();
        var prefs=Get(main,"prefs");
        var logic=Get(main,"logic");
        var hostType=main.GetType();
        var apply=hostType.GetMethod("ApplyDisplays",Access)!;
        var status=hostType.GetField("displayQueued",Access)!;
        var counts=new List<(int alive,uint user,uint gdi,double memory)>();
        int inspections=0,docks=0,turns=0;
        object New(string type,params object?[] args)=>Activator.CreateInstance(a.GetType("Island."+type,true)!,args)!;
        object View(string name)=>Enum.Parse(a.GetType("Island.View")!,name);
        void Flag(Window n,string name,object value)=>hostType.GetField(name,Access)!.SetValue(n,value);
        void Pref(string key,object value)=>prefs.GetType().GetProperty(key,Access)!.SetValue(prefs,value);
        void Apply(Forms.Screen[] devices){
            var previous=CurrentWindows(main);
            apply.Invoke(main,new object[]{devices});
            foreach(var w in previous){
                if(!(bool)Get(w,"closing"))continue;
                if(w.IsVisible||!((bool)Get(w,"test")))throw new Exception("removed fixture is still visible");
                retired.Add(new WeakReference(w));
            }
        }
        void SetState(int bits){
            var value=New("PrivacyState",New("CaptureGroup",4,0,0,(bits&1)!=0),New("CaptureGroup",2,0,0,(bits&2)!=0));
            value.GetType().GetProperty("LocationActive",Access)!.SetValue(value,(bits&4)!=0);
            Call(main,"SetPrivacy",value,true);
        }
        void Inspect(Forms.Screen[] current,string stage){
            var views=CurrentWindows(main);
            if(views.Length!=current.Length||leader!=(nint)Get(views[0],"handle")||
                !views.Select(v=>((Forms.Screen)Get(v,"display")).DeviceName).Order().SequenceEqual(current.Select(d=>d.DeviceName).Order()))
                throw new Exception($"membership {stage} actual={views.Length} requested={current.Length}");
            foreach(var n in views){
                var handle=(nint)Get(n,"handle");var b=((Forms.Screen)Get(n,"display")).Bounds;
                var box=HostBox(n);var dpi=WindowDpi(handle);
                double visual=VisualTreeHelper.GetDpi(n).PixelsPerInchX;
                if(GetForegroundWindow()==handle||n.Opacity!=0||!n.IsVisible||(bool)Get(n,"closing")||
                    Math.Abs(visual-dpi)>.2||box.Top!=b.Top||Math.Abs(box.Left+box.Right-b.Left-b.Right)>2||
                    !ReferenceEquals(Get(n,"logic"),logic)||!ReferenceEquals(Get(n,"prefs"),prefs))
                    throw new Exception($"displaced {stage} {box} screen={b} dpi={dpi}/{visual}");
                var frame=(FrameworkElement)Get(n,"frame");var water=Get(n,"water");
                foreach(string name in new[]{"Near","Far","Third"}){
                    var drop=Region(water,name);
                    if(!drop.IsEmpty&&(!double.IsFinite(drop.Right)||drop.Left<-.2||drop.Right>frame.ActualWidth+.21))
                        throw new Exception($"{stage} {name} outside frame {drop} vs {frame.ActualWidth}");
                }
                inspections++;
            }
        }
        async Task Turn(int realMs,int fastMs){
            await RenderTurn(main,endurance?realMs:fastMs);turns++;
        }
        async Task Sample(int step){
            await RenderTurn(main,125);
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            await RenderTurn(main,50);
            var snapshot=GC.GetGCMemoryInfo(GCKind.FullBlocking);
            var memory=(snapshot.HeapSizeBytes-snapshot.FragmentedBytes)/1048576d;
            if(!double.IsFinite(memory)||memory<=0)throw new InvalidOperationException("invalid managed heap measurement");
            process.Refresh();var privateSize=process.PrivateMemorySize64/1048576d;
            var alive=retired.Count(x=>x.IsAlive);
            var user=GuiObjects(process.Handle,1);var gdi=GuiObjects(process.Handle,0);
            counts.Add((alive,user,gdi,memory));
            Log($"LIFE step={step} elapsed={lifetime.Elapsed.TotalSeconds:F1}s checked={inspections} retired={retired.Count} reachable={alive} USER={user} GDI={gdi} managedMiB={memory:F2} privateMiB={privateSize:F2}");
        }
        var agent=New("CodexState",true,"本周剩余 69%","","正在执行",new[]{"桌面适配演示"},true);
        var song=New("MediaInfo","窗外来信","示例",true,TimeSpan.FromSeconds(67),TimeSpan.FromSeconds(240),true,true,true,null);
        var windows=new (int width,int height)[]{(440,348),(573,451),(826,536),(856,621),(718,576),(697,431),(340,411),(717,535),(931,371)};
        int viewports=0,crossings=0;
        uint lastDpi=WindowDpi(leader);
        async Task Reflow(int step){
            var display=((Forms.Screen)Get(main,"display")).Bounds;
            var handle=(nint)Get(main,"handle");
            var dpi=WindowDpi(handle);
            if(dpi!=lastDpi)crossings++;
            lastDpi=dpi;
            var body=(Border)Get(main,"page");
            var page=body.Child;
            var frame=(FrameworkElement)Get(main,"frame");
            var nav=(FrameworkElement)Get(main,"navigationRail");
            foreach(int j in new[]{(step%windows.Length),(step*5+1)%windows.Length,-1}){
                System.Drawing.Rectangle bounds=display;
                if(j>=0){
                    var (w,h)=windows[j];
                    int width=Math.Min(display.Width,(int)Math.Round(w*dpi/96d)),height=Math.Min(display.Height,(int)Math.Round(h*dpi/96d));
                    bounds=new(display.Left+(display.Width-width)/2,display.Top,width,height);
                }
                Call(main,"ApplyViewport",bounds,bounds,dpi);
                await RenderTurn(main,endurance?382:72);
                main.UpdateLayout();
                var host=HostBox(main);
                if(!ReferenceEquals(page,body.Child)||!ReferenceEquals(nav,Get(main,"navigationRail"))||
                    !bounds.Contains(host)||Math.Abs(host.Left+host.Right-bounds.Left-bounds.Right)>2||
                    Math.Abs(VisualTreeHelper.GetDpi(main).PixelsPerInchX-dpi)>.1)
                    throw new Exception($"reflow {step}/{j} {bounds} rendered {host} navChanged={!ReferenceEquals(nav,Get(main,"navigationRail"))}");
                var at=nav.PointToScreen(new Point(nav.ActualWidth*.875,nav.ActualHeight*.5));
                int x=(int)Math.Round(at.X),y=(int)Math.Round(at.Y);
                var packed=(nint)((x&65535)|((y&65535)<<16));
                object[] args={handle,0x84,(nint)0,packed,false};
                var hit=(nint)hostType.GetMethod("WndProc",Access)!.Invoke(main,args)!;
                var holder=(StackPanel)body.Child;
                if(holder.Children[2] is ScrollViewer scroller){
                    if(!endurance||step<10||hit==-1)Log($"FLOW step={step}/{j} body={holder.ActualHeight:F1} des={holder.DesiredSize.Height:F1} scroll={scroller.ActualHeight:F1}/{scroller.MaxHeight:F1} cap={Get(main,"capacity")} navAt={x},{y} goal={Get(main,"end")} frame={frame.Clip.Bounds} hit={hit}");
                }
                if((endurance||(double)Get(main,"sampledPhase")==1)&&(!host.Contains(x,y)||(bool)args[4]&&hit==-1))
                    throw new Exception($"reflow tab lost hit {step}/{j} host={host} tab={x},{y} hit={hit} frame={frame.Clip.Bounds}");
                viewports++;
            }
        }
        Pref("MessagesEnabled",true);
        int steps=rounds>0?rounds:endurance?(hybrid?216:168):18;
        await Sample(0);
        for(int i=0;i<steps;i++){
            stopwatch.Restart();
            Pref("Floating",i%2==0);Pref("SmartDisplays",i%3==0);
            Call(logic,"Clear");
            var expected=i%2==0?swapped:original;
            foreach(var n in CurrentWindows(main)){
                Flag(n,"media",i%4==1?song:null!);
                Flag(n,"agent",agent);
                Flag(n,"desktop",Enum.Parse(a.GetType("Island.Desktop")!,i%4==2?"Slim":"Normal"));
                Call(n,"Collapse");Flag(n,"peek",true);Call(n,"Draw",true,false);
            }
            SetState(i%8);
            await Turn(45+(i%8)*31,17);
            Apply(expected);
            await Turn(417,35);
            Inspect(expected,"swap-"+i);
            foreach(var n in CurrentWindows(main))Call(n,"Collapse");
            if(i%3==0)Call(main,"ReceiveMessage","微信 · 演示","显示器重连时的临时通知");
            SetState((i+3)%8);
            await Turn(35+(i%9)*24,20);
            // Alternate the survivor independently of the primary swap.
            // Otherwise a two-screen test always reflows the same monitor.
            var single=new[]{expected[(i/2)%expected.Length]};
            Apply(single);docks++;
            await Turn(380,38);
            Inspect(single,"detach-"+i);
            Call(main,"Open",View(i%2==0?"Settings":"Location"));
            await Turn(431,22);
            if(hybrid)await Reflow(i);
            var page=((Border)Get(main,"page")).Child;
            Flag(main,"modal",true);
            try{
                Apply(original);
                if(CurrentWindows(main).Length!=1)throw new Exception("monitor set replaced during modal work");
            }finally{Flag(main,"modal",false);}
            Apply(original);
            await Turn(450,55);
            Inspect(original,"reconnect-"+i);
            if(!ReferenceEquals(page,((Border)Get(main,"page")).Child))throw new Exception("active page lost on reconnect "+i);
            Call(main,"Collapse");
            // Simulate a burst of pending display changes followed by the
            // authoritative list. Production broadcasts do not accumulate.
            for(int k=0;k<22;k++)Call(main,"QueueDisplays");
            if(!(bool)status.GetValue(main)!)throw new Exception("burst not queued");
            await Turn(330,300);
            if((bool)status.GetValue(main)!)throw new Exception("burst pending after dispatcher turns");
            Inspect(original,"burst-"+i);
            Call(logic,"Clear");SetState(0);
            foreach(var n in CurrentWindows(main)){
                Flag(n,"desktop",Enum.Parse(a.GetType("Island.Desktop")!,"Full"));Call(n,"Draw",true,false);
            }
            await Turn(440,16);
            foreach(var n in CurrentWindows(main)){
                Flag(n,"desktop",Enum.Parse(a.GetType("Island.Desktop")!,"Normal"));Call(n,"Draw",true,false);
            }
            await Turn(400,16);
            Inspect(original,"resume-"+i);
            if(endurance&&stopwatch.ElapsedMilliseconds<3880)await Task.Delay((int)(3880-stopwatch.ElapsedMilliseconds));
            if((i+1)%(endurance?12:6)==0)await Sample(i+1);
        }
        await Task.Delay(1350);
        await Sample(steps);
        var after=counts.Last();var warm=counts[1];
        Log($"SOAK loops={steps} unplugs={docks} turns={turns} windowChecks={inspections} steadyUserDelta={(int)after.user-(int)warm.user} steadyGdiDelta={(int)after.gdi-(int)warm.gdi} minutes={lifetime.Elapsed.TotalMinutes:F2}");
        if(hybrid){
            Log($"VARIED reflows={viewports} crossScale={crossings}");
            Yes(viewports==steps*3,"all reflows preserved targets");
            Yes(!mixedPair||crossings>=steps/3,"both members of a mixed DPI pair survive disconnection");
        }
        Yes(retired.Count<=1||after.alive<=2,"retired fixture windows are collectible");
        Yes(after.user<=warm.user+12&&after.gdi<=warm.gdi+15,"no sustained growth in UI handles");
        Yes(after.memory-warm.memory<10,"managed size stable after disposal");
        Yes(turns==steps*9&&inspections>steps*4,"all planned transitions rendered");
    }
}
