using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    sealed partial class IslandList
    {
        ScrollContentPresenter? portal;
        ScrollBar? bar;
        Thumb? thumb;
        LinearGradientBrush? veil;
        double veilHeight;

        public override void OnApplyTemplate(){
            ReleaseGrip();
            base.OnApplyTemplate();
            portal=GetTemplateChild("PART_ScrollContentPresenter") as ScrollContentPresenter;
            bar=GetTemplateChild("PART_VerticalScrollBar") as ScrollBar;
            UpdateEnds();
        }
        protected override void OnScrollChanged(ScrollChangedEventArgs e){
            base.OnScrollChanged(e);
            UpdateEnds();
        }
        // A small fade appears only in the direction with more rows. It is
        // bound to the viewport, not the scrollable extent or the thumb.
        // The first and last item are completely legible at their end stop.
        void UpdateEnds(){
            if(!IsLoaded||portal==null)return;
            double height=portal.ActualHeight;
            if(ScrollableHeight<.25||height<36||SystemParameters.HighContrast||IsKeyboardFocusWithin){
                if(veil!=null){portal.ClearValue(OpacityMaskProperty);veil=null;}
                return;
            }
            if(thumb==null&&bar!=null&&ComputedVerticalScrollBarVisibility==Visibility.Visible){
                bar.ApplyTemplate();
                if(bar.Template?.FindName("PART_Track",bar) is Track {Thumb:{} grip}){
                    thumb=grip;
                    grip.MouseEnter+=GripHover;grip.MouseLeave+=GripHover;
                    grip.DragStarted+=GripDown;grip.DragCompleted+=GripUp;
                }
            }
            double band=Math.Min(6.5,height*.067);
            if(veil==null||Math.Abs(veilHeight-height)>.01){
                veilHeight=height;
                veil=new LinearGradientBrush(new GradientStopCollection{
                    new(Colors.White,0),new(Colors.White,band/height),
                    new(Colors.White,1-band/height),new(Colors.White,1)
                },new Point(0,0),new Point(0,height)){MappingMode=BrushMappingMode.Absolute};
                portal.OpacityMask=veil;
            }
            static void End(GradientStop stop,double space,double width){
                byte alpha=(byte)Math.Round(255-201*Ease(space/width));
                if(stop.Color.A!=alpha)stop.Color=Color.FromArgb(alpha,255,255,255);
            }
            End(veil.GradientStops[0],VerticalOffset,band);
            End(veil.GradientStops[3],ScrollableHeight-VerticalOffset,band);
        }
        void ReleaseGrip(){
            if(portal!=null&&veil!=null)portal.ClearValue(OpacityMaskProperty);
            veil=null;
            if(thumb==null)return;
            thumb.MouseEnter-=GripHover;thumb.MouseLeave-=GripHover;
            thumb.DragStarted-=GripDown;thumb.DragCompleted-=GripUp;
            thumb=null;
        }
        static void GripHover(object sender,MouseEventArgs e){
            var source=(Thumb)sender;
            if(!source.IsDragging)TintGrip(source,e.RoutedEvent==Mouse.MouseEnterEvent,false);
        }
        static void GripDown(object sender,DragStartedEventArgs e)=>TintGrip((Thumb)sender,true,true);
        static void GripUp(object sender,DragCompletedEventArgs e)=>TintGrip((Thumb)sender,((Thumb)sender).IsMouseOver,false);
        static void TintGrip(Thumb thumb,bool over,bool held){
            if(thumb.Template?.FindName("grip",thumb) is not Border stroke)return;
            if(stroke.RenderTransform is not ScaleTransform scale)stroke.RenderTransform=scale=new ScaleTransform();
            if(stroke.Background is not SolidColorBrush ink||ink.IsFrozen)
                stroke.Background=ink=new SolidColorBrush(Color.FromRgb(80,80,87));
            double width=held?1.55:over?1.34:1;
            Color tone=held?Color.FromRgb(118,208,190):over?Color.FromRgb(145,146,158):Color.FromRgb(80,80,87);
            double from=scale.ScaleX;var tint=ink.Color;
            scale.ScaleX=width;ink.Color=tone;
            int time=held?90:over?132:167;
            scale.BeginAnimation(ScaleTransform.ScaleXProperty,Animate?Travel(from,width,time,over?Float:Dissolve):null);
            ink.BeginAnimation(SolidColorBrush.ColorProperty,Animate?
                new ColorAnimation(tint,tone,TimeSpan.FromMilliseconds(time)){FillBehavior=FillBehavior.Stop}:null);
        }
    }
}
