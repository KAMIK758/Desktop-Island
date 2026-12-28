using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Threading.Tasks;
using Forms=System.Windows.Forms;
using Bounds=System.Drawing.Rectangle;

static partial class Integration
{
    static async Task MonitorRetarget(Window main,Window[] peers,System.Reflection.Assembly a){
        var prefs=Get(main,"prefs");
        var logic=Get(main,"logic");
        int breaks=0,retargets=0;
        foreach(var n in peers){
            var monitor=(Forms.Screen)Get(n,"display");
            var dpi=WindowDpi((nint)Get(n,"handle"));
            var frame=(FrameworkElement)Get(n,"frame");
            var page=(Border)Get(n,"page");
            void Area(int w,int h){
                int width=(int)Math.Round(w*dpi/96d);
                var bounds=monitor.Bounds;
                var virtualScreen=new Bounds(bounds.Left+(bounds.Width-width)/2,bounds.Top,width,(int)Math.Round(h*dpi/96d));
                Call(n,"ApplyViewport",virtualScreen,virtualScreen,dpi);
            }
            double Height(string field="currentOutline"){
                var value=Get(n,field);
                return (double)value.GetType().GetProperty("Height")!.GetValue(value)!;
            }
            foreach(bool floating in new[]{true,false})
            foreach(int delay in new[]{32,77,120}){
                Call(logic,"Clear");
                prefs.GetType().GetProperty("Floating")!.SetValue(prefs,floating);
                Call(n,"AlignWindow");
                Call(n,"Collapse");Call(n,"Draw",false,false);await RenderTurn(n,42);
                var tab=Enum.Parse(a.GetType("Island.View")!,"Settings");
                Call(n,"Open",tab);
                await Task.Delay(delay);
                var old=page.Child;
                double h=Height(),phase=(double)Get(n,"sampledPhase"),previousEnd=Height("end");
                // The input dispatcher can run several render frames later,
                // especially during a cold load. Observe the first clip built
                // with the new target and the immediately preceding clip.
                double before=h,next=double.NaN,firstPhase=double.NaN;
                var timer=System.Diagnostics.Stopwatch.StartNew();
                double firstMs=-1;
                var descriptor=System.ComponentModel.DependencyPropertyDescriptor.FromProperty(UIElement.ClipProperty,typeof(Grid))!;
                EventHandler sampled=(_,_)=>{
                    if(double.IsFinite(next))return;
                    if(Math.Abs(Height("end")-previousEnd)<.001){before=Height();return;}
                    next=Height();firstPhase=(double)Get(n,"sampledPhase");firstMs=timer.Elapsed.TotalMilliseconds;
                };
                descriptor.AddValueChanged(frame,sampled);
                try{
                    Area(902,434);
                    await n.Dispatcher.InvokeAsync(()=>n.UpdateLayout(),DispatcherPriority.Input);
                }finally{descriptor.RemoveValueChanged(frame,sampled);}
                var goal=Height("end");var id=$"{dpi} floating={floating} change={delay}";
                double later=Height();
                if(!double.IsFinite(next)&&Math.Abs(previousEnd-goal)>.001)
                    throw new Exception($"no first reflow clip for {id}");
                if(!double.IsFinite(next))next=later;
                h=before;
                var travel=Math.Abs(next-h);var remain=Math.Abs(goal-h);
                bool running=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast&&phase<.55&&previousEnd-h>95;
                bool jump=running&&remain>66&&(Math.Abs(next-goal)<.001||travel>.05);
                if(jump)breaks++;
                if(running&&Math.Abs(previousEnd-goal)>4)retargets++;
                Log($"CHANGE {id} phase={phase:F3} y0={h:F2} y1={next:F2} goal={goal:F2} jump={jump} f={firstPhase:F4} firstMs={firstMs:F1} inputMs={timer.Elapsed.TotalMilliseconds:F1} later={later:F2}");
                Yes(ReferenceEquals(page.Child,old),id+" preserves content");
                await RenderTurn(n,635);
                var b=frame.PointToScreen(new Point(frame.ActualWidth*.5,frame.Clip.Bounds.Bottom));
                Yes(Math.Abs(Height()-Height("end"))<.01&&b.Y<=HostBox(n).Bottom+.01,id+" settles inside new viewport");
                Call(n,"Collapse");
                await Task.Delay(68);
                Area(535,682);await RenderTurn(n,57);
                n.GetType().GetField("peek",Access)!.SetValue(n,true);Call(n,"Draw",true,false);
                await Task.Delay(48);Area(980,672);
                await RenderTurn(n,615);
                var rect=frame.Clip.Bounds;
                var center=frame.PointToScreen(new Point(rect.Left+rect.Width*.5,rect.Top));
                Yes(Math.Abs(center.X-monitor.Bounds.Left-monitor.Bounds.Width*.5)<=1.2&&
                    (bool)Get(n,"peek")&&Get(n,"shape").ToString()=="Peek",id+" responsive preview after reversed shrink");
            }
            Call(n,"Collapse");Call(n,"AlignWindow");await RenderTurn(n,98);
        }
        Log($"MOVE tests={peers.Length*6} inflight={retargets} discontinuities={breaks}");
        Yes(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast||retargets>=peers.Length*2,"covered active, changing targets");
        Yes(breaks==0,"a changed work area never snaps an opening panel to its target");
    }
}
