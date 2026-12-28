using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Island;
internal partial class Notch
{
    // Only compare the role and the in-process value stamp. An updated task
    // does not keep a reference to the outgoing text or visual subtree.
    readonly Dictionary<string,int> captions=new();
    TextBlock RefreshInk(TextBlock label,string role){
        int id=label.Text.GetHashCode(StringComparison.Ordinal);
        if(rollOnDraw&&captions.TryGetValue(role,out var previous)&&previous!=id)
            Arrival(label,3.2,172,.46);
        captions[role]=id;
        return label;
    }
    readonly Dictionary<string,string> numbers=new();
    (Mode Mode,View View,HoverView Hover) numberContext;
    bool rollOnDraw;
    void PrepareNumbers(Shape before,bool motion){
        var current=(mode,view,hoverView);
        rollOnDraw=motion&&Animate&&shape==before&&numberContext==current;
        if(!rollOnDraw){numbers.Clear();captions.Clear();}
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

    // Determine one direction per value. Minutes, seconds and carried
    // digits must travel together (01:00 -> 00:59, 90% -> 89%, -9 -> -8).
    static int RollDirection(string old,string next){
        static long Value(string text){
            long value=0;
            foreach(var c in text)if(char.IsAsciiDigit(c))
                value=Math.Min(1_000_000_000_000L,value*10+(c-'0'));
            return text.StartsWith('-')||text.StartsWith('−')?-value:value;
        }
        return Value(next)>=Value(old)?1:-1;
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
            int direction=RollDirection(old,next);
            var roll=Curve(.30,.015,.24,1);
            var start=label.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
            var shifts=new List<(TranslateTransform Offset,DoubleAnimationUsingKeyFrames Animation)>();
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
                int delay=Math.Min(3,shifts.Count/2)*9;
                void Digit(char value,bool incoming){
                    var glyph=Text(value.ToString(),label.FontSize,label.Foreground);
                    glyph.FontFamily=label.FontFamily;glyph.FontWeight=label.FontWeight;
                    glyph.TextTrimming=TextTrimming.None;
                    glyph.Height=box.Height;
                    Canvas.SetLeft(glyph,box.X);
                    var shift=new TranslateTransform();
                    glyph.RenderTransform=shift;
                    double line=direction*box.Height;
                    var glide=Travel(incoming?line:0,incoming?0:-line,189,roll,0,delay);
                    glide.FillBehavior=FillBehavior.HoldEnd;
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
