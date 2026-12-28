using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Controls;
using System.Windows.Media;
using System.Linq;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Reflection;

static partial class Integration
{
    static IEnumerable<Button> DescendantButtons(DependencyObject top){
        if(top is Button b)yield return b;
        for(int j=0;j<VisualTreeHelper.GetChildrenCount(top);j++)
            foreach(var child in DescendantButtons(VisualTreeHelper.GetChild(top,j)))yield return child;
    }
    static async Task ControlProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        var windows=CurrentWindows(main);
        int rebuilt=0,targets=0,total=0,outside=0,failed=0,changed=0,remained=0,labels=0;
        double inputShift=0,depth=0;
        static void Cross(Button b,bool enter)=>b.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice,Environment.TickCount){
            RoutedEvent=enter?Mouse.MouseEnterEvent:Mouse.MouseLeaveEvent,Source=b});
        static void Pressure(Button b,bool press)=>b.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice,Environment.TickCount,MouseButton.Left){
            RoutedEvent=press?UIElement.PreviewMouseLeftButtonDownEvent:UIElement.PreviewMouseLeftButtonUpEvent,Source=b});
        static bool Owns(Window n,Button b,Point p)=>n.InputHitTest(p) is DependencyObject hit&&(hit==b||b.IsAncestorOf(hit));
        var moving=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        foreach(bool pill in new[]{true,false})foreach(var type in new[]{"peek","panel","duet","alerts"}){
            stage(type,pill,true);
            if(type=="panel"){
                foreach(var n in windows){
                    set(n,"opened",true);set(n,"peek",false);set(n,"view",Enum.Parse(a.GetType("Island.View")!,"Home"));
                    Call(n,"Draw",false,false);n.UpdateLayout();
                }
            }
            await Task.Delay(365);
            var cases=new List<(Window n,Button b,Point[] points,Point top,Point limit)>();
            foreach(var n in windows){
                foreach(var b in DescendantButtons(n)){
                    bool chat=Equals(b.Tag,"LiveChatNotice"),snip=AutomationProperties.GetAutomationId(b)=="RegionSnip";
                    bool known=chat||snip||Equals(b.Tag,"AppShortcut")||
                        b.Content is TextBlock t&&t.FontFamily.Source.Contains("Fluent")&&b.ActualWidth<40;
                    if(!known||b.ActualWidth<=6||!b.IsVisible||!b.IsEnabled)continue;
                    double w=b.ActualWidth,h=b.ActualHeight;
                    Point Ref(double x,double y)=>b.TranslatePoint(new Point(x,y),n);
                    var checks=new[]{Ref(.25,h*.5),Ref(w-.25,h*.5),Ref(w*.5,.25),Ref(w*.5,h-.25),Ref(w*.5,h*.5)};
                    if(checks.Any(p=>!Owns(n,b,p))){Log($"UNTESTED {type} tag={b.Tag} label={AutomationProperties.GetName(b)} real={n.InputHitTest(checks[3])?.GetType().Name} {w:F1}x{h:F1} failed=[{string.Join(",",checks.Select(p=>Owns(n,b,p)))}]");outside++;continue;}
                    if(snip&&(b.ToolTip!=null||ToolTipService.GetIsEnabled(b)))labels++;
                    cases.Add((n,b,checks,Ref(0,0),Ref(w,h)));
                    Cross(b,true);
                }
            }
            await Task.Delay(148);
            void Inspect(){
                foreach(var (n,b,points,a0,a1) in cases){
                    // Leaving a held alert intentionally replaces it. Check the
                    // new row, since the previous button is off the visual tree.
                    if(!n.IsAncestorOf(b)&&Equals(b.Tag,"LiveChatNotice")){
                        var next=DescendantButtons(n).FirstOrDefault(x=>Equals(x.Tag,"LiveChatNotice")&&x.IsVisible);
                        if(next==null||!points.All(p=>Owns(n,next,p)))failed++;
                        else if(next.Template?.FindName("over",next) is not Border {Background:null}||
                            next.Template.FindName("box",next) is not Border {Opacity:1})changed++;
                        rebuilt++;continue;
                    }
                    double err=Math.Max((b.TranslatePoint(new Point(),n)-a0).Length,
                        (b.TranslatePoint(new Point(b.ActualWidth,b.ActualHeight),n)-a1).Length);
                    if(err>12)Log($"JUMP {type} {b.Tag} {err:F2}");
                    inputShift=Math.Max(inputShift,err);
                    foreach(var p in points){if(!Owns(n,b,p))failed++;total++;}
                    var layer=b.Template?.FindName("over",b) as Border;
                    var body=b.Template?.FindName("box",b) as Border;
                    var art=b.Template?.FindName("glyphs",b) as FrameworkElement;
                    if(Equals(b.Tag,"LiveChatNotice")){
                        if(layer?.Background!=null||body?.Opacity!=1)changed++;
                    }else{
                        if(art!=null)depth=Math.Max(depth,Math.Abs(1-art.RenderTransform.Value.M11));
                        if(b.Content is FrameworkElement element)depth=Math.Max(depth,Math.Abs(1-element.RenderTransform.Value.M11));
                    }
                }
            }
            Inspect();
            foreach(var (_,b,_,_,_) in cases)Pressure(b,true);
            await Task.Delay(101);Inspect();
            foreach(var (_,b,_,_,_) in cases){Pressure(b,false);Cross(b,false);}
            await Task.Delay(48);
            foreach(var (_,b,_,_,_) in cases){Cross(b,true);Pressure(b,true);}
            await Task.Delay(28);
            foreach(var (_,b,_,_,_) in cases){Cross(b,false);Pressure(b,false);}
            await Task.Delay(280);Inspect();
            foreach(var (_,b,_,_,_) in cases){
                var art=b.Template?.FindName("glyphs",b) as FrameworkElement;
                if(!b.RenderTransform.Value.IsIdentity||art!=null&&!art.RenderTransform.Value.IsIdentity||
                    b.Template?.FindName("over",b) is Border layer&&layer.ReadLocalValue(Border.BackgroundProperty)!=DependencyProperty.UnsetValue)remained++;
            }
            targets+=cases.Count;
        }
        Log(FormattableString.Invariant($"PRESS buttons={targets} taps={total} skipped={outside} rebuilt={rebuilt} shifted={inputShift:F3} maxPress={depth:F3} missed={failed} chatWash={changed} residual={remained} tips={labels}"));
        Yes(targets>=12&&total>=180,"button targets include preview, panel, shortcut and notices");
        Yes(outside==0&&failed==0&&inputShift<.05,"a depressed icon never shrinks its clickable area");
        Yes(changed==0&&labels==0&&remained==0,"no chat wash, tooltip or residual pointer ink");
        Yes(!moving||depth>.045,"the artwork itself responds");
    }
}
