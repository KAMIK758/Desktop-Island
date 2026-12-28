using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Island;

internal partial class Notch
{
    // Local brush only while the pointer is above this button or settling.
    // Never animate a shared style brush, the keyboard outline or live chat.
    static void HoverInk(object sender,MouseEventArgs e){
        if(sender is not Button b||VisualTreeHelper.GetChildrenCount(b)==0||b.Tag is "LiveChatNotice"||!b.IsEnabled||
           b.Template?.FindName("over",b) is not Border layer)return;
        if(!Animate){layer.ClearValue(Border.BackgroundProperty);return;}
        bool enter=e.RoutedEvent==Mouse.MouseEnterEvent;
        var wash=layer.ReadLocalValue(Border.BackgroundProperty) as SolidColorBrush;
        if(wash==null){
            if(!enter)return;
            layer.Background=wash=new SolidColorBrush(Color.FromArgb(35,255,255,255)){Opacity=.13};
        }
        double from=wash.Opacity;
        wash.Opacity=enter?1:0;
        var fade=Travel(from,wash.Opacity,enter?129:164,enter?Float:Dissolve);
        if(!enter)fade.Completed+=(_,_)=>{
            if(wash.Opacity<=.001&&layer.Background==wash)layer.ClearValue(Border.BackgroundProperty);
        };
        wash.BeginAnimation(Brush.OpacityProperty,fade);
    }
    static void PressInk(object sender,MouseButtonEventArgs e)=>
        SetButtonTone(sender,e.LeftButton==MouseButtonState.Pressed);
    static void ReleaseInk(object sender,MouseEventArgs e)=>SetButtonTone(sender,false);
    static void SetButtonTone(object sender,bool pressed){
        if(sender is not Button b||VisualTreeHelper.GetChildrenCount(b)==0||!b.IsEnabled||b.Tag is "LiveChatNotice"||!Animate||
           b.Template?.FindName("box",b) is not Border body)return;
        body.BeginAnimation(OpacityProperty,Travel(body.Opacity,pressed?.76:1,pressed?77:139,Float));
    }
}
