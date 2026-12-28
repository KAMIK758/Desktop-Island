using System;
using System.Windows;
using System.Linq;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Reflection;
using System.Threading.Tasks;
static partial class Integration
{
    static async Task ScrubProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int points=0,measure=0,arrange=0,outside=0,stale=0,exits=0,turns=0;
        double miss=0,worst=0;
        bool motion=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        foreach(bool pill in new[]{true,false}){
            stage("duet",pill,true);
            foreach(var n in CurrentWindows(main)){
                var music=Get(n,"media");music.GetType().GetProperty("CanSeek",Access)!.SetValue(music,true);
                set(n,"peek",true);set(n,"hoverView",Enum.Parse(n.GetType().GetNestedType("HoverView",BindingFlags.NonPublic)!,"Player"));
                Call(n,"Draw",false,false);n.UpdateLayout();await Task.Delay(110);
                var area=(Border)Get(n,"seekSurface");
                var hint=(Border)Get(n,"seekHint");
                var dot=(Border)Get(n,"seekDot");
                var layer=(Canvas)hint.Parent;
                var bar=(Border)Get(n,"progressFill");
                var key=DescendantButtons(n).First(b=>System.Windows.Automation.AutomationProperties.GetName(b)=="暂停");
                var y=key.TranslatePoint(default,n).Y;
                void Focus(bool on)=>Call(n,"SetSeekFocus",on);
                void Aim(double x,double y=8)=>Call(n,"TrackPointer",music,new Point(x,y));
                double Shown()=>hint.Visibility==Visibility.Visible?hint.Opacity:0;
                double DotScale()=>dot.RenderTransform.Value.M11;
                set(n,"scrubbing",true);Aim(8);n.UpdateLayout();await Task.Delay(202);
                foreach(double u in Enumerable.Range(0,139).Select(i=>i/138d).Concat(Enumerable.Range(0,43).Select(i=>1-i/42d))){
                    double x=area.ActualWidth*u;
                    Aim(x);
                    if(!bar.IsMeasureValid)measure++;
                    if(!layer.IsArrangeValid)arrange++;
                    n.UpdateLayout();
                    double left=hint.TranslatePoint(default,area).X;
                    if(left<-.75||left+hint.ActualWidth>area.ActualWidth+.75)outside++;
                    miss=Math.Max(miss,Math.Abs(bar.Width*bar.RenderTransform.Value.M11-352*u));
                    if(Math.Abs(key.TranslatePoint(default,n).Y-y)>.1)stale++;
                    points++;
                }
                // Fast edge crossings retain the current alpha and scale.
                set(n,"scrubbing",false);
                for(int i=0;i<4;i++){
                    Focus(false);await Task.Delay(41+i*5);
                    if(Shown()>.01&&Shown()<.999)exits++;
                    double opacity=Shown(),size=DotScale();
                    Aim(176);
                    if(motion)worst=Math.Max(worst,Math.Max(Math.Abs(Shown()-opacity),Math.Abs(DotScale()-size)));
                    turns++;await Task.Delay(69);
                }
                Focus(false);await Task.Delay(254);
                if(hint.Visibility!=Visibility.Collapsed||dot.Visibility!=Visibility.Collapsed||
                    Math.Abs(((ScaleTransform)Get(n,"railScale")).ScaleY-1)>.001)stale++;
                set(n,"scrubbing",true);Aim(area.ActualWidth,53);
                if(!(bool)Get(n,"seekAway")||((TextBlock)Get(n,"seekLabel")).Text!="松开取消")stale++;
                Call(n,"CancelScrub");
                if(hint.Visibility!=Visibility.Collapsed||(bool)Get(n,"scrubbing"))stale++;
                Call(n,"Collapse");
            }
        }
        Log(FormattableString.Invariant($"SCRUB points={points} measureDirty={measure} arrangeDirty={arrange} escaped={outside} miss={miss:F5} smooth={exits}/{turns} discontinuity={worst:F5} stale={stale}"));
        Yes(points>=360&&miss<.01&&outside==0&&stale==0,"cue stays inside both rails, accurate fill, immediate cancel and no layout shift");
        Yes(measure==0&&arrange==0,"pointer motion does not invalidate the fill or cue layer layout");
        Yes(!motion||exits*4>=turns*3&&worst<.001,"seek hints ease out and continue on quick return");
    }
}
