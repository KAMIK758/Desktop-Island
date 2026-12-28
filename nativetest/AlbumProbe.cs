using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Linq;

static partial class Integration
{
    static async Task AlbumProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var prefs=Get(main,"prefs");
        prefs.GetType().GetProperty("WheelReturn",Access)!.SetValue(prefs,true);
        var peers=CurrentWindows(main);
        bool motion=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        static (Rect image,double title,double baseline,Rect button,bool hit) Position(Window n){
            var page=(FrameworkElement)Get(n,"page");
            var key=DescendantButtons(page).First(b=>AutomationProperties.GetName(b)=="打开播放应用");
            var image=(FrameworkElement)key.Content;
            var title=Nodes(page).OfType<TextBlock>().Single(t=>t.Text=="远山来信");
            Rect Box(FrameworkElement el)=>el.TransformToAncestor(page).TransformBounds(new Rect(el.RenderSize));
            var center=key.TranslatePoint(new Point(key.ActualWidth/2,key.ActualHeight/2),n);
            var hit=n.InputHitTest(center) as DependencyObject;
            return (Box(image),Box(title).X,Box(title).Y,Box(key),hit==key||hit!=null&&key.IsAncestorOf(hit));
        }
        double yJump=0,jump=0,xJump=0,offset=0,gap=500;
        int linked=0,samples=0,broken=0,badEnd=0;
        foreach(bool pill in new[]{true,false}){
            stage("duet",pill,true);
            foreach(var n in peers){set(n,"peek",true);Call(n,"Draw",false,false);n.UpdateLayout();}
            await Task.Delay(130);
            foreach(int ms in new[]{327,347,78,59,92,46,40,180,364,354}){
                var before=peers.Select(Position).ToArray();
                for(int k=0;k<peers.Length;k++){
                    var n=peers[k];
                    bool player=Get(n,"hoverView").ToString()=="Player";
                    Call(n,"SwitchHoverView",player?120:-120,new Point(n.Width/2,34));n.UpdateLayout();
                }
                var start=peers.Select(Position).ToArray();
                for(int k=0;k<peers.Length;k++){
                    if(motion){
                        jump=Math.Max(jump,Math.Abs(before[k].image.Width-start[k].image.Width));
                        xJump=Math.Max(xJump,Math.Abs(before[k].title-start[k].title));
                        yJump=Math.Max(yJump,Math.Abs(before[k].baseline-start[k].baseline));
                    }
                }
                foreach(var delay in new[]{12,Math.Min(55,ms)-12,Math.Max(ms-55,0)}){
                    await Task.Delay(delay);
                    for(int k=0;k<peers.Length;k++){
                        var state=Position(peers[k]);
                        if(delay==12)yJump=Math.Max(yJump,Math.Abs(before[k].baseline-state.baseline));
                        var box=state.image;
                        if(!state.hit||box.Width<36||box.Width>55||Math.Abs(box.Width-box.Height)>1)broken++;
                        if(box.Width>39&&box.Width<52.1)linked++;
                        if(delay>200&&Math.Abs(box.Width-state.button.Width)>.1)badEnd++;
                        gap=Math.Min(gap,state.title-box.Right);
                        offset=Math.Max(offset,Math.Abs(state.button.Y-start[k].button.Y));
                        samples++;
                    }
                }
            }
        }
        Log(FormattableString.Invariant($"ALBUM samples={samples} link={linked} firstSizeJump={jump:F3} firstLabelJump={xJump:F3} firstBaselineStep={yJump:F3} controlShift={offset:F3} minGap={gap:F3} errors={broken} rest={badEnd}"));
        Yes(broken==0&&badEnd==0&&offset<.1&&gap>=5,"size, title clearance, click target and exact end pose");
        Yes(!motion||jump<.85&&xJump<1.1&&yJump<3.5&&linked>=16,"album and label continue from the current pose on every reversal");
    }
}
