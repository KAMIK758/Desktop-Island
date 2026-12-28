using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Threading.Tasks;
using System.Linq;

static partial class Integration
{
    static async Task ValueGrid(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        stage("calm",true,true);
        await Task.Delay(310);
        int measurements=0,pairs=0,trimmed=0;
        double delta=0,boundary=0,least=200;
        var levels=new[]{96,101,106,110,115,120,128,132,144,150,156,168,173,180,192,216,240,264,288,336,360,384,432,480};
        foreach(int dpi in levels){
            double physical=dpi/96d;
            foreach(var (start,after,size) in new[]{("5 小时剩余 6","%",12.5),("本周剩余 9","%",13d),
                ("5 小时剩余 9.","%",13d),("上次 · 本周剩余 8","%",12.5),("−1","°C",33d),
                ("-","°C",18d),("","°C",13d),("24:0","",22d),("1:56:0","",22d)}){
                double width=0,anchor=0;
                foreach(int i in Enumerable.Range(0,10)){
                    string value=start+i+after;
                    var label=new TextBlock{Text=value,FontSize=size,FontWeight=FontWeights.SemiBold,
                        TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap,
                        MaxWidth=after=="%"?156:double.PositiveInfinity,HorizontalAlignment=HorizontalAlignment.Right};
                    var card=(Grid)Call(main,"Number",label,"display-sample")!;
                    var root=new Border{UseLayoutRounding=true,Child=card,Width=250,Height=76};
                    VisualTreeHelper.SetRootDpi(root,new DpiScale(physical,physical));
                    root.Measure(new Size(250,76));root.Arrange(new Rect(0,0,250,76));root.UpdateLayout();
                    var end=label.ContentStart.GetInsertionPosition(LogicalDirection.Forward).GetPositionAtOffset(start.Length+1)!;
                    double x=end.GetCharacterRect(LogicalDirection.Backward).Left;
                    if(i==0){width=label.ActualWidth;anchor=x;}
                    if(!double.IsFinite(x)||x<1||x>label.ActualWidth+.05||label.ActualHeight<8)trimmed++;
                    else least=Math.Min(least,label.ActualWidth-x);
                    delta=Math.Max(delta,Math.Abs(width-label.ActualWidth)*physical);
                    boundary=Math.Max(boundary,Math.Abs(x-anchor)*physical);
                    measurements++;
                }
                pairs++;
            }
        }
        Log(FormattableString.Invariant($"COUNTERS dpi={levels.Length} templates={pairs} total={measurements} widthShiftPx={delta:F3} suffixShiftPx={boundary:F3} minRoom={least:F2} clipped={trimmed}"));
        Yes(measurements==2160&&trimmed==0&&delta<.05,"numeric field widths stay fixed on fractional monitors");
        Yes(boundary<.05,"units and percent signs stay on the same column");
    }
}
