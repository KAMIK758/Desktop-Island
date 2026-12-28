using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Island;
internal partial class Notch
{
    bool snipping;
    CancellationTokenSource? selection;
    internal Func<Uri,string,Task<bool>>? snipTest=null;
    internal Func<bool>? snipOverlayTest=null;

    FrameworkElement PreviewTemperature(Reading reading,double size)=>
        Row(SharedPart(Part.Degrees,Temperature(reading,size)),Space(8),SnipButton());

    static readonly Geometry snipMark=MakeSnipMark();
    static Geometry MakeSnipMark(){
        var mark=Geometry.Parse("M1.5,6 V3.5 Q1.5,1.5 3.5,1.5 H6 M12,1.5 H14.5 Q16.5,1.5 16.5,3.5 V6 M16.5,12 V14.5 Q16.5,16.5 14.5,16.5 H12 M6,16.5 H3.5 Q1.5,16.5 1.5,14.5 V12 M5,6 H13 V12 H5 Z");
        mark.Freeze();return mark;
    }
    Button SnipButton(){
        var mark=new System.Windows.Shapes.Path{
            Data=snipMark,Width=18,Height=18,Stroke=White,StrokeThickness=1.42,
            StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round
        };
        var button=Btn(mark,BeginSnip,Muted,null,32,30);
        button.IsTabStop=button.Focusable=false;
        ToolTipService.SetIsEnabled(button,false);
        AutomationProperties.SetName(button,"Windows 截图工具");
        AutomationProperties.SetAutomationId(button,"RegionSnip");
        return React(button,mark);
    }

    async void BeginSnip(){
        var host=leader;
        if(closing||host.closing||host.snipping||!peek||shape!=Shape.Peek||opened||
           (test&&(host.snipTest==null||host.snipOverlayTest==null))||
           host.members.Any(n=>n.modal||n.dragging||n.receivingDrop||n.scrubbing))return;
        var windows=host.members.Where(n=>n.IsVisible&&!n.closing).ToArray();
        host.snipping=true;
        using var request=host.selection=new CancellationTokenSource();
        bool failed=false;
        try{
            host.edgeWatch.Stop();
            host.SyncMessagePause();
            foreach(var n in windows){
                n.Hide();
                n.CollapseCore(false);
            }
            // Hand the clean desktop to Windows only after all the islands
            // and their shadows have left the composition tree.
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Render);
            if(host.closing)return;
            failed=!await host.StartWindowsSnip(handle,request.Token);
        }catch(OperationCanceledException)when(request.IsCancellationRequested){
        }catch(Exception){
            failed=true;
        }finally{
            host.selection=null;
            host.snipping=false;
            if(!host.closing){
                // Screens may have been unplugged while the Windows overlay
                // hid us. Reconcile while the old HWNDs are still invisible.
                if(!test||host.screenCheck)host.SyncDisplays(true);
                foreach(var n in windows){
                    if(n.closing)continue;
                    if(!n.test)n.desktop=n.InspectDesktop(out n.maxOwner);
                    n.Draw(false);
                    n.AlignWindow();
                    n.Show();
                }
                host.UpdateEdgeWatch();
                host.SyncMessagePause();
                if(failed)host.Notify("无法打开 Windows 截图工具，请检查是否已安装","",1);
            }
        }
    }
}
