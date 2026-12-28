using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;

static partial class Integration
{
    // Unplug the other view logically by removing only its page. The
    // monitor-roster test separately destroys the native windows.
    static async Task SharedProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        var peers=CurrentWindows(main).ToArray();
        var normal=Enum.Parse(a.GetType("Island.Desktop")!,"Normal");
        var hidden=Enum.Parse(a.GetType("Island.Desktop")!,"Full");
        var old=new List<WeakReference>();
        int same=0,reuse=0,checks=0,stops=0;
        void Draw(Window n,bool hide){
            set(n,"desktop",hide?hidden:normal);
            Call(n,"Draw",false,false);n.UpdateLayout();
        }
        foreach(bool sky in new[]{true,false}){
            FrameworkElement Mark(Window n)=>sky?Nodes((DependencyObject)Get(n,"page")).OfType<Canvas>().First(c=>Equals(c.Tag,"WeatherMotion")):(Image)Get(n,"breathingLogo");
            Transform Active(Window n)=>sky?((Panel)Mark(n)).Children.OfType<System.Windows.Shapes.Path>()
                .First(p=>p.Stroke!=null&&p.RenderTransform is TranslateTransform).RenderTransform:Mark(n).RenderTransform;
            double State(Window n)=>sky?Active(n).Value.OffsetY:Active(n).Value.M11;
            stage(sky?"sky":"work",true,true);
            await RenderTurn(main,336);
            foreach(var owner in peers){
                var other=peers.FirstOrDefault(n=>n!=owner);
                if(other==null)continue;
                var first=Active(owner);
                for(int i=0;i<40;i++){
                    var before=State(owner);
                    old.Add(new WeakReference(Mark(other)));
                    Draw(other,true);
                    await RenderTurn(main,32);
                    if(!Active(owner).HasAnimatedProperties)stops++;
                    double between=State(owner);
                    Draw(other,false);
                    await RenderTurn(main,34);
                    if(!Active(other).HasAnimatedProperties||before==between&&between==State(owner))stops++;
                    if(ReferenceEquals(first,Active(other)))same++;
                    if(Math.Abs(State(owner)-State(other))>(sky?.82:.003))throw new Exception("Phase diverges on reconnection");
                    checks++;
                }
                if(first==Active(owner))reuse++;
            }
            foreach(var n in peers)Draw(n,true);
            await RenderTurn(main,509);
            stage("calm",true,true);
            await RenderTurn(main,470);
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            int held=old.Count(item=>item.IsAlive);
            Log($"SHARED sky={sky} changes={checks} reused={same} stable={reuse} paused={stops} stale={held}/{old.Count}");
            Yes(stops==0&&held==0,"closing one view does not interrupt the survivor or retain old controls");
            // A single screen is a separate reference graph in WPF. A
            // Freezable can have one inheritance context until it is detached.
            WeakReference OnlyView(){
                old.Add(new WeakReference(Mark(main)));
                return new WeakReference(Active(main));
            }
            stage(sky?"sky":"work",true,false);
            await RenderTurn(main,370);
            var last=OnlyView();
            stage("calm",true,false);
            await RenderTurn(main,460);
            GC.Collect();GC.WaitForPendingFinalizers();GC.Collect();
            bool running=last.Target is Transform {HasAnimatedProperties:true};
            held=old.Count(item=>item.IsAlive);
            Log($"LAST sky={sky} animated={running} viewRefs={held} transformRefs={(last.IsAlive?1:0)}");
            Yes(!running&&held==0&&!last.IsAlive,"the last view releases weather and Codex resources");
        }
        if(peers.Length>1)Yes(checks==80*peers.Length&&reuse==2*peers.Length&&same==checks,
            "both monitors reuse the same animation when reconnecting in either direction");
    }
}
