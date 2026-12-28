using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using System.Windows.Input;
using System.Windows.Shapes;
using Path=System.Windows.Shapes.Path;
namespace Island;
internal partial class Notch
{
    static readonly SolidColorBrush White=B("#F7F8FB"), Grey=B("#B3B4BF"), Dim=B("#858792"),
        Mint=B("#71E4CA"), Orange=B("#FFB38F"), Gold=B("#FFD278"), Blue=B("#A2CBFF"),
        Muted=B("#1B1C20"),Selection=B("#143832"),Line=B("#303136"),Ink=B("#060608");
    // Palette and vector paths are application constants. Reuse their frozen
    // resources instead of reparsing every time a different surface opens.
    static class DrawingCache
    {
        internal static readonly Dictionary<string,SolidColorBrush> Palette=new(StringComparer.Ordinal);
        internal static readonly Dictionary<string,Geometry> Weather=new(StringComparer.Ordinal);
    }
    static readonly FontFamily glyphFamily=new("Segoe Fluent Icons, Segoe MDL2 Assets");
    static readonly FontFamily uiFamily=new("Segoe UI Variable Text, Microsoft YaHei UI");
    static SolidColorBrush B(string hex){
        var palette=DrawingCache.Palette;
        if(palette.TryGetValue(hex,out var brush))return brush;
        var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return palette[hex]=b;
    }
    static Geometry WeatherGlyph(string data){
        var weatherShapes=DrawingCache.Weather;
        if(weatherShapes.TryGetValue(data,out var shape))return shape;
        var path=Geometry.Parse(data);
        path.Freeze();
        return weatherShapes[data]=path;
    }
    static TextBlock Text(string s,double size=13,Brush? color=null,bool semibold=false,double max=double.PositiveInfinity)
        =>new(){Text=s.Replace('\n',' ').Replace('\r',' '),Foreground=color??White,FontSize=size,FontWeight=semibold?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap,MaxWidth=max};
    new static TextBlock Icon(string glyph,double size=16,Brush? color=null){
        var i=Text(glyph,size,color);i.FontFamily=glyphFamily;return i;
    }
    static T MarginOf<T>(T element,double l=0,double t=0,double r=0,double b=0) where T:FrameworkElement{element.Margin=new(l,t,r,b);return element;}
    static T Center<T>(T e)where T:FrameworkElement{e.HorizontalAlignment=HorizontalAlignment.Center;return e;}
    static Border Space(double w=0,double h=0)=>new(){Width=w,Height=h};
    static Border Divider()=>new(){Height=1,Background=Line,Margin=new(0,10,0,8)};
    static StackPanel Stack(params UIElement[] elements){var p=new StackPanel();foreach(var e in elements)p.Children.Add(e);return p;}
    static StackPanel Row(params UIElement[] elements){var p=Stack(elements);p.Orientation=Orientation.Horizontal;p.VerticalAlignment=VerticalAlignment.Center;return p;}
    static Grid Split(UIElement start,UIElement end,bool fitStart=false)
    {
        var p=new Grid();
        var stretch=new GridLength(1,GridUnitType.Star);
        p.ColumnDefinitions.Add(new(){Width=fitStart?GridLength.Auto:stretch});
        p.ColumnDefinitions.Add(new(){Width=fitStart?stretch:GridLength.Auto});
        Grid.SetColumn(end,1);p.Children.Add(start);p.Children.Add(end);
        return p;
    }
    static Border Box(UIElement child,Brush? brush=null,double radius=12,int pad=10)
        =>new(){Background=brush??Muted,CornerRadius=new(radius),Padding=new(pad),Child=child,VerticalAlignment=VerticalAlignment.Center};
    static IslandList Scroll(UIElement body,double limit=200)=>new IslandList(){Content=body,MaxHeight=limit,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,PanningMode=PanningMode.VerticalOnly};
    static Button Btn(object content,Action action,Brush? bg=null,string? tip=null,double width=double.NaN,double height=31)
    {
        var b=new Button{Content=content,Height=height,Width=width,Background=bg??Brushes.Transparent,ToolTip=tip};
        if(!double.IsNaN(width))b.Padding=new(0);
        if(tip!=null)AutomationProperties.SetName(b,tip);
        b.Click+=(_,_)=>action();
        if(Animate){
            b.MouseEnter+=HoverInk;b.MouseLeave+=HoverInk;
            b.PreviewMouseLeftButtonDown+=PressInk;
            b.PreviewMouseLeftButtonUp+=PressInk;
            b.LostMouseCapture+=ReleaseInk;
        }
        return b;
    }
    static Button Symbol(string glyph,string label,Action action,Brush? color=null,int size=16,Brush? bg=null,int w=32)
        =>React(Btn(Icon(glyph,size,color),action,bg,label,w,w));
    static TextBox Input(string text,double w,int limit)
        =>new(){Width=w,MaxLength=limit,FontSize=14,Text=text,Background=Muted,BorderThickness=new(0),Padding=new(9,4,6,4),CaretBrush=White,Foreground=White,
            Height=32,VerticalContentAlignment=VerticalAlignment.Center,SelectionBrush=Mint};
    static Border Disc(string glyph,Brush color,Brush bg,int size=36)
        =>new(){Width=size,Height=size,CornerRadius=new(size/2),Background=bg,Child=Center(Icon(glyph,size*0.49,color)),VerticalAlignment=VerticalAlignment.Center};

    static Border Sleeve(MediaInfo? m,double size)
    {
        var b=new Border {Height=size,Width=size,CornerRadius=new(Math.Max(4,size*.21)),ClipToBounds=true,VerticalAlignment=VerticalAlignment.Center};
        if(m?.Cover!=null)b.Background=new ImageBrush(m.Cover){Stretch=Stretch.UniformToFill};
        else{
            b.Background=new LinearGradientBrush(Color.FromRgb(252,181,136),Color.FromRgb(105,66,116),65);
            b.Child=Center(Icon("\uEC4F",size*.5));
        }
        return b;
    }
    FrameworkElement Cover(MediaInfo? m,double size,bool shortcut=true)
    {
        var b=Sleeve(m,size);
        // A paused track's full-width button has its own in-island navigation.
        if(!shortcut||m==null)return React(b);
        string source=m.SourceAppId;
        return Shortcut(SongPart(Part.Cover,b),size,"打开播放应用",source);
    }

    static readonly BitmapSource ChatGptMark=LoadChatGptMark();
    static BitmapSource LoadChatGptMark()
    {
        using var file=typeof(Notch).Assembly.GetManifestResourceStream("Island.Assistant.png")
            ??throw new InvalidOperationException("Missing assistant icon resource");
        var mark=BitmapFrame.Create(file,BitmapCreateOptions.None,BitmapCacheOption.OnLoad);
        mark.Freeze();
        return mark;
    }
    Button ChatGptIcon()
    {
        var logo=new Image{Source=ChatGptMark,Width=16,Height=16,VerticalAlignment=VerticalAlignment.Center,
            SnapsToDevicePixels=true,IsHitTestVisible=false};
        RenderOptions.SetBitmapScalingMode(logo,BitmapScalingMode.HighQuality);
        AutomationProperties.SetName(logo,"ChatGPT");
        taskMark=logo;
        BindBreathing(logo);
        var shortcut=Shortcut(logo,16,"打开 ChatGPT",null);
        DetailTip(shortcut,TaskTip);
        return shortcut;
    }

}
