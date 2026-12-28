using System;
using System.Windows;
using System.Windows.Media;
using System.Threading.Tasks;
static partial class Integration
{
    static async Task DepthProbe(Window main,object home,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int samples=0,changes=0,lost=0,still=0,bad=0;
        double step=0,dMax=0;
        foreach(bool pill in new[]{false,true})foreach(string scene in new[]{"calm","work"}){
            stage(scene,pill,true);
            await Task.Delay(167);
            foreach(var n in CurrentWindows(main)){
                var paint=n.GetType().GetMethod("PaintOutline",Access)!.CreateDelegate<Action<double>>(n);
                var shine=(FrameworkElement)Get(n,"highlight");
                var pane=(FrameworkElement)Get(n,"Glass");
                var shift=(TranslateTransform)Get(n,"highlightOffset");
                double Bright()=>shine.Visibility==Visibility.Visible?shine.Opacity:0;
                void draw(bool open,bool peek,bool move){
                    set(n,"opened",open);set(n,"peek",peek);set(n,"view",home);
                    Call(n,"Draw",move,false);n.UpdateLayout();
                }
                // Pad short, medium and long impulses. Check synchronously
                // so a new dispatcher pass cannot mask an initial zero frame.
                foreach(double moment in new[]{.09,.14,.26,.33,.431,.51,.60,.73}){
                    draw(false,false,false);draw(false,true,true);paint(moment);
                    for(int i=0;i<4;i++){
                        double a=Bright(),x=shift.X,y=shift.Y;
                        double old=pane.IsVisible?pane.Opacity:0;
                        draw(i%2==0,false,true);
                        double b=Bright();
                        if(a>.02){
                            changes++;
                            if(b==0)lost++;
                            dMax=Math.Max(dMax,Math.Abs(a-b));
                            step=Math.Max(step,Math.Sqrt(Math.Pow(shift.X-x,2)+Math.Pow(shift.Y-y,2)));
                        }
                        if(Math.Abs(old-(pane.IsVisible?pane.Opacity:0))>.025)bad++;
                        for(int k=1;k<=12;k++){
                            paint(moment*k/12);samples++;
                            if(!double.IsFinite(shift.X)||Math.Abs(shift.X)>.78||!double.IsFinite(Bright())||
                                shine.IsHitTestVisible||pane.IsHitTestVisible||pane.Effect!=null)bad++;
                        }
                    }
                    draw(false,false,false);
                    if(Bright()>.0001||pane.IsVisible!=pill)still++;
                }
                await Task.Delay(25);
            }
        }
        Log(FormattableString.Invariant($"RIM reversals={changes} samples={samples} extinguished={lost} maxOpacityJump={dMax:F4} maxPositionJump={step:F4} artifacts={bad} residual={still}"));
        Yes(samples>=1536&&changes>70,"sufficient material reversals");
        Yes(lost==0&&dMax<.001&&step<.001,"moving reflection survives a reversal at its own intensity and position");
        Yes(bad==0&&still==0,"no hit target, blur surface, residual light or discontinuous shadow");
    }
}
