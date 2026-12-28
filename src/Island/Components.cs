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
    static SolidColorBrush B(string hex){var b=new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));b.Freeze();return b;}
    static TextBlock Text(string s,double size=13,Brush? color=null,bool semibold=false,double max=double.PositiveInfinity)
        =>new(){Text=s.Replace('\n',' ').Replace('\r',' '),Foreground=color??White,FontSize=size,FontWeight=semibold?FontWeights.SemiBold:FontWeights.Normal,
            VerticalAlignment=VerticalAlignment.Center,TextTrimming=TextTrimming.CharacterEllipsis,TextWrapping=TextWrapping.NoWrap,MaxWidth=max};
    new static TextBlock Icon(string glyph,double size=16,Brush? color=null){
        var i=Text(glyph,size,color);i.FontFamily=new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");return i;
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
    static ScrollViewer Scroll(UIElement body,double limit=200)=>new(){Content=body,MaxHeight=limit,VerticalScrollBarVisibility=ScrollBarVisibility.Auto,HorizontalScrollBarVisibility=ScrollBarVisibility.Disabled,CanContentScroll=false,PanningMode=PanningMode.VerticalOnly};
    static Button Btn(object content,Action action,Brush? bg=null,string? tip=null,double width=double.NaN,double height=31)
    {
        var b=new Button{Content=content,Height=height,Width=width,Background=bg??Brushes.Transparent,ToolTip=tip};
        if(!double.IsNaN(width))b.Padding=new(0);
        if(tip!=null)AutomationProperties.SetName(b,tip);
        b.Click+=(_,_)=>action();
        return b;
    }
    static Button Symbol(string glyph,string label,Action action,Brush? color=null,int size=16,Brush? bg=null,int w=32)
        =>React(Btn(Icon(glyph,size,color),action,bg,label,w,w));
    static TextBox Input(string text,double w,int limit)
        =>new(){Width=w,MaxLength=limit,FontSize=14,Text=text,Background=Muted,BorderThickness=new(0),Padding=new(9,4,6,4),CaretBrush=White,Foreground=White,
            Height=32,VerticalContentAlignment=VerticalAlignment.Center,SelectionBrush=Mint};
    static Border Disc(string glyph,Brush color,Brush bg,int size=36)
        =>new(){Width=size,Height=size,CornerRadius=new(size/2),Background=bg,Child=Center(Icon(glyph,size*0.49,color)),VerticalAlignment=VerticalAlignment.Center};
    static FrameworkElement WeatherArt(Reading? r,double size,bool expanded=false)
    {
        if(r==null)return Icon("\uE9CA",size*.86,Gold);
        var c=new Canvas {Width=40,Height=40};
        void Draw(string d,Brush b,bool fill=true,double stroke=2.5){
            c.Children.Add(new Path {Data=Geometry.Parse(d),Fill=fill?b:null,Stroke=fill?null:b,StrokeThickness=stroke,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
        }
        bool clear=r.Code==0,some=r.Code<=2;
        if(some && r.Day){
            if(clear)Draw("M20,2L20,6 M20,34L20,38 M2,20L6,20 M34,20L38,20 M7,7L10,10 M30,30L33,33 M7,33L10,30 M30,10L33,7",Gold,false);
            c.Children.Add(MarginOf(new Ellipse{Width=clear?21:18,Height=clear?21:18,Fill=new LinearGradientBrush(Color.FromRgb(255,222,112),Color.FromRgb(255,151,59),90)},clear?9.5:3,clear?9.5:4));
        }else if(some)Draw(clear?"M28,5 A16,16 0 1 0 36,26 Q13,32 28,5":"M21,3 A11,11 0 1 0 28,19 Q12,22 21,3",B("#F6E6AF"));
        Path? cloud=null;
        if(!clear){
            cloud=new Path{Data=Geometry.Parse("M10,26 A7,7 0 0 1 11,12 A10,10 0 0 1 31,13 A6.5,6.5 0 0 1 31,26 Z"),Fill=new LinearGradientBrush(Colors.White,Color.FromRgb(168,204,244),90)};
            if(some)cloud.RenderTransform=new TranslateTransform(0,6);else if(r.Code==3)cloud.RenderTransform=new TranslateTransform(0,3);
            c.Children.Add(cloud);
            if(r.Code is 45 or 48)Draw("M7,30L30,30M12,35L34,35",Grey,false);
            else if(r.Code>=95)Draw("M19,23 L27,23 20,30 24,30 13,40 16,32 13,32Z",Gold);
            else if(r.Code>=51&&!(expanded&&Animate&&r.Code is 71 or 73 or 75 or 77 or 85 or 86))Draw("M12,30L10,34 M21,30L18,37 M30,30L28,34",r.Code is 71 or 73 or 75 or 77 or 85 or 86?White:Blue,false,3);
        }
        if(expanded)WeatherMotion(c,r,cloud);
        var icon=new Viewbox{Child=c,Width=size,Height=size,VerticalAlignment=VerticalAlignment.Center};
        return size>=22?React(icon):icon;
    }
    FrameworkElement Cover(MediaInfo? m,double size,bool shortcut=true)
    {
        var b=new Border {Height=size,Width=size,CornerRadius=new(Math.Max(4,size*.21)),ClipToBounds=true,VerticalAlignment=VerticalAlignment.Center};
        if(m?.Cover!=null)b.Background=new ImageBrush(m.Cover){Stretch=Stretch.UniformToFill};
        else{
            b.Background=new LinearGradientBrush(Color.FromRgb(252,181,136),Color.FromRgb(105,66,116),65);
            b.Child=Center(Icon("\uEC4F",size*.5));
        }
        // A paused track's full-width button has its own in-island navigation.
        if(!shortcut||m==null)return React(b);
        string source=m.SourceAppId;
        return Shortcut(b,size,"打开播放应用",source);
    }
    FrameworkElement Wave(bool play=true)
    {
        var p=Row();
        for(int i=0;i<5;i++){
            var bar=new Border{Background=Orange,Width=2.6,Height=play?new[]{7,14,18,11,7}[i]:4,CornerRadius=new(2),Margin=new(1.1,0,1.1,0),VerticalAlignment=VerticalAlignment.Center};
            if(play&&Animate){
                var scale=new ScaleTransform();
                bar.RenderTransformOrigin=new Point(.5,.5);bar.RenderTransform=scale;
                int span=new[]{310,230,380,240,290}[i];
                var a=new DoubleAnimation(4/bar.Height,1,TimeSpan.FromMilliseconds(span)){
                    EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},
                    AutoReverse=true,RepeatBehavior=RepeatBehavior.Forever,
                    BeginTime=TimeSpan.FromMilliseconds(-((Now+i*61)%(span*2)))};
                bar.Loaded+=(_,_)=>scale.BeginAnimation(ScaleTransform.ScaleYProperty,a);
                bar.Unloaded+=(_,_)=>scale.BeginAnimation(ScaleTransform.ScaleYProperty,null);
            }
            p.Children.Add(bar);
        }
        p.Height=20;return p;
    }
    // The desktop app supplies a transparent white mark for dark surfaces.
    // Keep one decoded image for both monitors, independent of the app's versioned path.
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
    static FrameworkElement TaskProgress()
    {
        var grid=new Grid{Width=16,Height=16,VerticalAlignment=VerticalAlignment.Center};
        grid.Children.Add(new Ellipse{Stroke=B("#31544E"),StrokeThickness=2});
        var arc=new Path{Data=Geometry.Parse("M8,1 A7,7 0 0 1 15,8"),Stroke=Mint,StrokeThickness=2,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round,Width=16,Height=16,RenderTransformOrigin=new(.5,.5)};
        var rot=new RotateTransform();
        arc.RenderTransform=rot;
        grid.Children.Add(arc);
        if(Animate){
            var a=new DoubleAnimation(0,360,TimeSpan.FromMilliseconds(1150)){RepeatBehavior=RepeatBehavior.Forever};
            grid.Loaded+=(_,_)=>rot.BeginAnimation(RotateTransform.AngleProperty,a);
            grid.Unloaded+=(_,_)=>rot.BeginAnimation(RotateTransform.AngleProperty,null);
        }
        return grid;
    }
}
