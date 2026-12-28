using System;
using System.Collections;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Threading.Tasks;

static partial class Integration
{
    static async Task SummaryProbe(Window main,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int count=0,samples=0,bad=0,overlap=0,missing=0,residue=0,clipped=0;
        foreach(bool pill in new[]{true,false})foreach(string state in new[]{"calm","work","sky"}){
            stage(state,pill,true);
            await Task.Delay(150);
            foreach(var n in CurrentWindows(main)){
                var page=(Border)Get(n,"page");var leaving=(Border)Get(n,"outgoing");
                var links=(IList)Get(n,"songLinks");
                var frame=(FrameworkElement)Get(n,"frame");
                foreach(bool peek in new[]{true,false}){
                    set(n,"peek",peek);Call(n,"Draw",true,false);n.UpdateLayout();
                    count++;
                    if(links.Count!=3)missing++;
                    int frames=0;
                    for(int k=0;k<20;k++){
                        await Task.Delay(9);
                        if(links.Count==0)continue;
                        frames++;
                        foreach(object link in links){
                            var kind=link.GetType().GetProperty("Kind",Access)?.GetValue(link)?.ToString()??"";
                            Border Box(string id)=>(Border)link.GetType().GetProperty(id,Access)!.GetValue(link)!;
                            var before=Box("Before");var after=Box("After");
                            Rect Bounds(Border box)=>box.TransformToAncestor(frame).TransformBounds(new Rect(box.RenderSize));
                            Rect a=Bounds(before),b=Bounds(after);
                            if((a.TopLeft-b.TopLeft).Length>.66||Math.Abs(a.Height-b.Height)>.66)bad++;
                            if(kind=="Headline"&&state=="calm"){
                                if(before.Opacity*leaving.Opacity>.015&&after.Opacity*page.Opacity>.015)overlap++;
                                if(after.Opacity*page.Opacity>.25&&after.Clip!=null&&after.Clip.Bounds.Width<after.ActualWidth-.42)clipped++;
                                if(before.Opacity*leaving.Opacity>.25&&before.Clip!=null&&before.Clip.Bounds.Width<before.ActualWidth-.42)clipped++;
                            }
                            if(kind is "Badge" or "Allowance" or "Sky" or "Degrees"){
                                var clip=frame.Clip.Bounds;
                                if(b.TopLeft.X<clip.Left-.8||b.Right>clip.Right+.8||b.Top<clip.Top-.8||b.Bottom>clip.Bottom+.8)clipped++;
                            }
                            samples++;
                        }
                    }
                    if(frames<3)missing++;
                    await Task.Delay(213);
                    if(links.Count>0||leaving.Child!=null||page.Opacity!=1||!((FrameworkElement)Get(n,"shell")).ClipToBounds)residue++;
                }
            }
        }
        Log($"COMPACT transitions={count} samples={samples} unpaired={missing} drift={bad} clips={clipped} textCollisions={overlap} residue={residue}");
        Yes(count>0&&samples>200&&missing==0,"paired marks and figures on both shapes and screens");
        Yes(bad==0&&overlap==0&&residue==0,"no double greetings, mismatched marks or residual layers");
        Yes(clipped==0,"quota, temperature and icon fit the moving outline bounds");
    }
}
