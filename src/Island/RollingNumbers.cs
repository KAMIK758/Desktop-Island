using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Automation.Peers;
using System.Globalization;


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
    readonly record struct Stroke(int Index,int Length,string Text,double Height,
        double Start=0,double End=0,int Delay=0);
    sealed record RollFrame(int Direction,double Started,List<Stroke> Strokes);
    sealed class DigitStrip:Canvas
    {
        public int Direction,Revision;
        public double Started;
        string? format;
        public void KeepWidth(TextBlock label){
            string key=string.Create(label.Text.Length,label.Text,static (chars,source)=>{
                for(int n=0;n<source.Length;n++)chars[n]=char.IsAsciiDigit(source[n])?'8':source[n];
            });
            if(format==key)return;
            format=key;
            var sample=Text(key,label.FontSize,label.Foreground);
            DigitMetrics(sample);
            sample.FontWeight=label.FontWeight;
            sample.Measure(new Size(double.PositiveInfinity,double.PositiveInfinity));
            label.MinWidth=Math.Min(label.MaxWidth,Math.Ceiling(sample.DesiredSize.Width+.35));
        }
        protected override AutomationPeer OnCreateAutomationPeer()=>new PaintPeer(this);
        public RollFrame? Pose(){
            if(Children.Count==0)return null;
            var glyphs=new List<Stroke>(Children.Count);
            foreach(TextBlock glyph in Children){
                if(glyph.Tag is not Stroke stamp||glyph.Height<=0)continue;
                double t=glyph.RenderTransform.Value.OffsetY/glyph.Height;
                glyphs.Add(stamp with{Height=t});
            }
            return glyphs.Count>0?new(Direction,Started,glyphs):null;
        }
    }
    readonly Dictionary<string,string> numbers=new();
    readonly Dictionary<string,DigitStrip> counters=new();
    readonly Dictionary<string,RollFrame> inFlight=new();
    (Mode Mode,View View,HoverView Hover) numberContext;
    bool rollOnDraw;
    void PrepareNumbers(Shape before,bool motion){
        var current=(mode,view,hoverView);
        rollOnDraw=motion&&Animate&&shape==before&&numberContext==current;
        inFlight.Clear();
        if(!rollOnDraw){numbers.Clear();captions.Clear();}
        else foreach(var pair in counters)if(pair.Value.Pose() is {} pose)inFlight[pair.Key]=pose;
        counters.Clear();
        numberContext=current;
    }
    Grid Temperature(Reading? reading,double size)=>Number(Text(reading?.Temp??"—",size,Gold,true),"temp");
    static readonly FontFamily DialFace=new("Segoe UI Variable Display, Segoe UI, Microsoft YaHei UI");
    static void DigitMetrics(TextBlock text){
        // Keep “7%” from kerning into the percent sign. A quarter-DIP
        // difference can shift every other glyph by a whole device pixel.
        text.FontFamily=DialFace;
        Typography.SetNumeralAlignment(text,FontNumeralAlignment.Tabular);
        Typography.SetKerning(text,false);
        TextOptions.SetTextFormattingMode(text,TextFormattingMode.Ideal);
        text.UseLayoutRounding=false;
    }
    Grid Number(TextBlock label,string key){
        DigitMetrics(label);
        var layer=new DigitStrip{IsHitTestVisible=false,ClipToBounds=true,UseLayoutRounding=false};
        layer.KeepWidth(label);
        counters[key]=layer;
        var holder=new Grid{Children={label,layer},HorizontalAlignment=label.HorizontalAlignment,
            VerticalAlignment=VerticalAlignment.Center};
        var prior=numbers.GetValueOrDefault(key);
        numbers[key]=label.Text;
        if(rollOnDraw&&prior!=null&&(prior!=label.Text||inFlight.ContainsKey(key)))
            Roll(label,layer,prior,label.Text,inFlight.GetValueOrDefault(key));
        return holder;
    }
    void SetNumber(TextBlock label,string key,string value){
        var old=label.Text;
        if(old==value)return;
        numbers[key]=label.Text=value;
        if(label.Parent is Grid grid&&grid.Children.Count==2&&grid.Children[1] is DigitStrip layer){
            layer.KeepWidth(label);
            if(Animate)Roll(label,layer,old,value,layer.Pose());
        }
    }

    // A label may contain two numbers ("5 小时剩余 9.9%"). The last
    // signed run is the actual value. Treat clocks as sexagesimal numbers.
    static (int Start,int Length) ValueRun(string text){
        int end=text.Length;
        while(end>0&&!char.IsAsciiDigit(text[end-1]))end--;
        int i=end;
        while(i>0&&(char.IsAsciiDigit(text[i-1])||text[i-1] is '.' or ':'))i--;
        if(i>0&&text[i-1] is '-' or '−')i--;
        return(i,end-i);
    }
    static int RollDirection(string old,string next){
        static double Value(string text){
            var (start,length)=ValueRun(text);
            var part=text.AsSpan(start,length);
            bool negative=part.Length>0&&part[0] is '-' or '−';
            if(negative)part=part[1..];
            double value=0;
            foreach(var range in part.Split(':')){
                if(!double.TryParse(part[range],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out var v))return 0;
                value=value*60+v;
            }
            return negative?-value:value;
        }
        return Value(next)>=Value(old)?1:-1;
    }

    // Arm before paint. DispatcherPriority.Loaded alone can show the new
    // string for one frame before the outgoing digit is put back on top.
    void Roll(TextBlock label,DigitStrip layer,string old,string next,RollFrame? prior){
        int version=++layer.Revision;
        layer.Children.Clear();label.Clip=null;
        var from=ValueRun(old);var to=ValueRun(next);
        if(from.Length==0||to.Length==0)return;
        if(old[..from.Start]!=next[..to.Start]||old[(from.Start+from.Length)..]!=next[(to.Start+to.Length)..]){
            Arrival(label,2,156,.58);return;
        }
        if(old==next&&prior==null)return;
        void OnLayout(object? sender,EventArgs args){
            if(closing||version!=layer.Revision||label.Text!=next){
                label.LayoutUpdated-=OnLayout;return;
            }
            if(!label.IsArrangeValid||label.ActualHeight<1||!page.IsAncestorOf(label))return;
            label.LayoutUpdated-=OnLayout;
            layer.Direction=old==next?prior?.Direction??1:RollDirection(old,next);
            MoveColumns(label,layer,old.Substring(from.Start,from.Length),next.Substring(to.Start,to.Length),
                to.Start,prior,version);
        }
        label.LayoutUpdated+=OnLayout;
    }

    static void MoveColumns(TextBlock label,DigitStrip layer,string old,string next,int index,RollFrame? prior,int version){
        var holes=new GeometryGroup();
        int direction=layer.Direction;
        // A background redraw with unchanged data continues the original
        // flight. A genuine value change instead starts at the visible pose.
        bool resume=prior!=null&&old==next;
        double now=VisualTime;
        layer.Started=resume?prior!.Started:now;
        double elapsed=Math.Max(0,now-layer.Started);
        if(resume&&elapsed>=193+prior!.Strokes.Max(s=>s.Delay))return;
        var start=label.ContentStart.GetInsertionPosition(LogicalDirection.Forward);
        var shifts=new List<(TranslateTransform Offset,DoubleAnimationUsingKeyFrames Animation)>();
        int columns=0;

        void Move(int relative,string before,string after){
            int i=index+relative;
            var carry=prior?.Strokes.Where(s=>s.Index==i&&s.Length==after.Length&&(resume||Math.Abs(s.Height)<.9999)).ToArray();
            if(before==after&&carry is not {Length:>0})return;
            var caret=start.GetPositionAtOffset(i);
            var end=caret?.GetPositionAtOffset(after.Length);
            if(caret==null||end==null)return;
            var a=caret.GetCharacterRect(LogicalDirection.Forward);
            var b=end.GetCharacterRect(LogicalDirection.Backward);
            if(a.IsEmpty||b.IsEmpty||b.Left-a.Left<1||b.Left>label.ActualWidth+1.5)return;
            var box=new Rect(a.Left,0,b.Left-a.Left,label.ActualHeight);
            holes.Children.Add(new RectangleGeometry(box));
            var visible=carry is {Length:>0}?carry:[new Stroke(i,after.Length,before,0)];
            var match=Array.FindIndex(visible,p=>p.Text==after);
            double distance=match>=0?visible[match].Height:direction*(1+Math.Max(0,visible.Max(x=>direction*x.Height)));
            int delay=carry!=null?0:Math.Min(3,columns)*7;
            columns++;
            void Place(Stroke stamp){
                var glyph=Text(stamp.Text,label.FontSize,label.Foreground);
                DigitMetrics(glyph);
                if(!resume)stamp=stamp with{Start=stamp.Height,End=stamp.Height-distance,Delay=delay};
                glyph.Tag=stamp;glyph.FontFamily=label.FontFamily;glyph.FontWeight=label.FontWeight;
                glyph.TextTrimming=TextTrimming.None;
                glyph.Height=box.Height;
                glyph.Measure(new Size(double.PositiveInfinity,box.Height));
                double width=glyph.DesiredSize.Width;
                // Preserve the percent/degree suffix when the column count changes.
                if(width>box.Width+.65)glyph.LayoutTransform=new ScaleTransform(box.Width/width,1);
                Canvas.SetLeft(glyph,box.X+Math.Max(0,box.Width-width));
                double y=stamp.Height*box.Height;
                var offset=new TranslateTransform(0,y);
                glyph.RenderTransform=offset;
                var glide=Travel(stamp.Start*box.Height,stamp.End*box.Height,193,CounterCurve,0,stamp.Delay);
                if(resume)glide.BeginTime=TimeSpan.FromMilliseconds(-elapsed);
                glide.FillBehavior=FillBehavior.HoldEnd;
                shifts.Add((offset,glide));
                layer.Children.Add(glyph);
            }
            foreach(var ink in visible)Place(ink);
            if(match<0&&!resume)Place(new Stroke(i,after.Length,after,distance));
        }
        bool samePlaces=old.Length==next.Length&&Enumerable.Range(0,next.Length)
            .All(i=>old[i]==next[i]||char.IsAsciiDigit(old[i])&&char.IsAsciiDigit(next[i]));
        if(samePlaces&&prior?.Strokes.Any(s=>s.Length>1)!=true){
            for(int i=next.Length-1;i>=0;i--)if(char.IsAsciiDigit(next[i]))Move(i,old[i].ToString(),next[i].ToString());
        }else Move(0,old,next);

        if(holes.Children.Count==0)return;
        var mask=new CombinedGeometry(GeometryCombineMode.Exclude,new RectangleGeometry(new Rect(label.RenderSize)),holes);
        mask.Freeze();
        label.Clip=mask;
        layer.OpacityMask=CounterFeather;
        shifts[^1].Animation.Completed+=(_,_)=>{
            if(label.Clip!=mask||layer.Revision!=version)return;
            label.Clip=null;layer.Children.Clear();layer.OpacityMask=null;
        };
        foreach(var (offset,animation) in shifts)offset.BeginAnimation(TranslateTransform.YProperty,animation);
    }
    static readonly KeySpline CounterCurve=Curve(.33,.015,.23,1);
    static readonly LinearGradientBrush CounterFeather=CounterMask();
    static LinearGradientBrush CounterMask(){
        var mask=new LinearGradientBrush(new GradientStopCollection{
            new(Colors.Transparent,0),new(Colors.White,.13),new(Colors.White,.87),new(Colors.Transparent,1)},90);
        mask.Freeze();return mask;
    }
}
