using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Island;
internal partial class Notch
{
    readonly Dictionary<string,string> numbers=new();
    (Mode Mode,View View,HoverView Hover) numberContext;
    bool rollOnDraw;
    void PrepareNumbers(Shape before,bool motion){
        var current=(mode,view,hoverView);
        rollOnDraw=motion&&Animate&&shape==before&&numberContext==current;
        if(!rollOnDraw)numbers.Clear();
        numberContext=current;
    }
    Grid Temperature(Reading? reading,double size)=>Number(Text(reading?.Temp??"—",size,Gold,true),"temp");
    Grid Number(TextBlock label,string key){
        var layer=new Canvas{IsHitTestVisible=false,ClipToBounds=true};
        var holder=new Grid{Children={label,layer},HorizontalAlignment=label.HorizontalAlignment,
            VerticalAlignment=VerticalAlignment.Center};
        var prior=numbers.GetValueOrDefault(key);
        numbers[key]=label.Text;
        if(rollOnDraw&&prior!=null&&prior!=label.Text)Roll(label,layer,prior,label.Text);
        return holder;
    }
    void SetNumber(TextBlock label,string key,string value){
        var old=label.Text;
        if(old==value)return;
        numbers[key]=label.Text=value;
        if(Animate&&label.Parent is Grid grid&&grid.Children.Count==2&&grid.Children[1] is Canvas layer)
            Roll(label,layer,old,value);
    }

    // Keep the original label accessible. Only mask the changing character
    // cells, using WPF's own layout positions at the monitor's actual DPI.
    void Roll(TextBlock label,Canvas layer,string old,string next){
        layer.Children.Clear();label.Clip=null;
        if(!old.Any(char.IsAsciiDigit)||!next.Any(char.IsAsciiDigit))return;
        Dispatcher.BeginInvoke(DispatcherPriority.Loaded,()=>{
            if(closing||!label.IsLoaded||!label.IsArrangeValid||label.Text!=next||
                !page.IsAncestorOf(label)||label.ActualHeight<1||layer.Children.Count!=0)return;
            var holes=new GeometryGroup();
            var clock=new DoubleAnimation(0,1,TimeSpan.FromMilliseconds(188)){
                EasingFunction=new CubicEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop};
            var start=label.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
            var shifts=new List<(TranslateTransform Offset,DoubleAnimation Animation)>();
            for(int i=next.Length-1,j=old.Length-1;i>=0&&j>=0;i--,j--){
                if(old[j]==next[i]||!char.IsAsciiDigit(old[j])||!char.IsAsciiDigit(next[i]))continue;
                var caret=start.GetPositionAtOffset(i);
                var after=caret?.GetPositionAtOffset(1);
                if(caret==null||after==null)continue;
                var a=caret.GetCharacterRect(LogicalDirection.Forward);
                var b=after.GetCharacterRect(LogicalDirection.Backward);
                if(a.IsEmpty||b.IsEmpty||b.Left-a.Left<1||b.Left>label.ActualWidth+1.5)continue;
                var box=new Rect(a.Left,0,b.Left-a.Left,label.ActualHeight);
                holes.Children.Add(new RectangleGeometry(box));
                int direction=next[i]>old[j]?1:-1;
                void Digit(char value,bool incoming){
                    var glyph=Text(value.ToString(),label.FontSize,label.Foreground);
                    glyph.FontFamily=label.FontFamily;glyph.FontWeight=label.FontWeight;
                    glyph.TextTrimming=TextTrimming.None;
                    glyph.Height=box.Height;
                    Canvas.SetLeft(glyph,box.X);
                    var shift=new TranslateTransform();
                    glyph.RenderTransform=shift;
                    var glide=clock.Clone();
                    glide.From=incoming?direction*box.Height:0;glide.To=incoming?0:-direction*box.Height;
                    shifts.Add((shift,glide));
                    layer.Children.Add(glyph);
                }
                Digit(old[j],false);Digit(next[i],true);
            }
            if(holes.Children.Count==0)return;
            var mask=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(label.RenderSize)),holes);
            mask.Freeze();
            label.Clip=mask;
            // Cleanup is driven by the last glyph, with no extra timer.
            shifts[^1].Animation.Completed+=(_,_)=>{
                if(label.Clip!=mask)return;
                label.Clip=null;layer.Children.Clear();
            };
            foreach(var (offset,animation) in shifts)offset.BeginAnimation(TranslateTransform.YProperty,animation);
        });
    }
}
