using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Island;
internal partial class Notch
{
    bool snipping;
    RegionSnip? selection;
    internal Func<Task<bool>>? snipTest=null;

    FrameworkElement PreviewTemperature(Reading reading,double size)=>
        Row(Temperature(reading,size),Space(8),SnipButton());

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
        AutomationProperties.SetName(button,"框选截屏");
        AutomationProperties.SetAutomationId(button,"RegionSnip");
        return React(button,mark);
    }

    async void BeginSnip(){
        var host=leader;
        if(closing||host.closing||host.snipping||!peek||shape!=Shape.Peek||opened||
           (test&&host.snipTest==null)||host.members.Any(n=>n.modal||n.dragging||n.receivingDrop||n.scrubbing))return;
        var windows=host.members.Where(n=>n.IsVisible&&!n.closing).ToArray();
        host.snipping=true;
        bool failed=false;
        try{
            host.edgeWatch.Stop();
            host.SyncMessagePause();
            foreach(var n in windows){
                n.Hide();
                n.CollapseCore(false);
            }
            // Let the entire island (including shadows and the second screen)
            // leave the composition tree before acquiring any screen pixels.
            await Dispatcher.InvokeAsync(()=>{},DispatcherPriority.Render);
            if(host.closing)return;
            if(test)await host.snipTest!();
            else{
                host.selection=new RegionSnip();
                await host.selection.Run();
            }
        }catch(Exception){
            failed=true;
        }finally{
            host.selection=null;
            host.snipping=false;
            if(!host.closing){
                foreach(var n in windows){
                    if(n.closing)continue;
                    if(!n.test)n.desktop=n.InspectDesktop(out n.maxOwner);
                    n.Draw(false);
                    n.Show();n.AlignWindow();
                }
                if(!test)host.SyncDisplays(false);
                host.UpdateEdgeWatch();
                host.SyncMessagePause();
                if(failed)host.Notify("截屏未能复制，请重试","",1);
            }
        }
    }
}
