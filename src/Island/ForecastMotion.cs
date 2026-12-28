using System.Diagnostics;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Island;

internal partial class Notch
{
    // The printed percentage remains the accessible value. This quiet
    // comparison never overshoots and never turns missing data into zero.
    sealed class RainMeter:Border
    {
        static readonly Brush Water=Fill();
        static Brush Fill(){
            var ink=new LinearGradientBrush(B("#64A7ED").Color,B("#A2DAFF").Color,2);
            ink.Freeze();return ink;
        }
        readonly ScaleTransform amount;
        public RainMeter(int? percent){
            Width=58;Height=2.25;CornerRadius=new(1.2);
            HorizontalAlignment=HorizontalAlignment.Center;
            IsHitTestVisible=false;
            Background=B("#2B3749");
            if(percent is null)Visibility=Visibility.Hidden;
            var ratio=Math.Clamp(percent??0,0,100)/100d;
            amount=new ScaleTransform(ratio,1);
            Child=new Border{Background=Water,CornerRadius=new(1.2),RenderTransformOrigin=new(0,.5),
                RenderTransform=amount};
        }
        public void Flow(int order){
            if(amount.ScaleX<=0||!Animate)return;
            double target=amount.ScaleX;
            amount.ScaleX=0;
            var path=Travel(0,target,243,Land,0,55+17*order);
            path.FillBehavior=FillBehavior.HoldEnd;
            path.Completed+=(_,_)=>{
                amount.ScaleX=target;
                amount.BeginAnimation(ScaleTransform.ScaleXProperty,null);
            };
            amount.BeginAnimation(ScaleTransform.ScaleXProperty,path);
        }
    }

    // The summary and its surrounding controls stay mounted. Only the strip
    // changes its desired size. Retiring ink is clipped above the moving
    // footer and is immediately absent from hit testing and UI Automation.
    sealed class ForecastSlot:Decorator
    {
        sealed class ForecastPeer(ForecastSlot slot):FrameworkElementAutomationPeer(slot)
        {
            protected override bool IsControlElementCore()=>false;
            protected override bool IsContentElementCore()=>false;
            protected override List<AutomationPeer>? GetChildrenCore()=>slot.Shown?base.GetChildrenCore():null;
        }
        protected override AutomationPeer OnCreateAutomationPeer()=>new ForecastPeer(this);
        readonly RectangleGeometry gate=new(){RadiusX=11,RadiusY=11};
        public bool Holding {get;set;}
        readonly TranslateTransform drift=new();
        int serial;
        public bool Shown {get;private set;}=true;
        public double Depth=>Child.DesiredSize.Height;
        public ForecastSlot(FrameworkElement detail){
            Child=detail;
            detail.RenderTransform=drift;
        }
        protected override Size MeasureOverride(Size availableSize){
            Child.Measure(new Size(FullWidth,double.PositiveInfinity));
            return new Size(FullWidth,Shown||Holding?Depth:0);
        }
        protected override Size ArrangeOverride(Size finalSize){
            Child.Arrange(new Rect(0,0,finalSize.Width,Depth));
            return finalSize;
        }
        public void Limit(double height){
            gate.Rect=new Rect(0,0,FullWidth,Math.Max(0,height));
            if(Clip!=gate)Clip=gate;
        }
        public void Settle(){
            if(Shown||Holding)ClearValue(ClipProperty);
            else Limit(0);
        }
        public void Move(bool show,bool entering,Action done){
            Shown=show;IsHitTestVisible=show;
            UIElementAutomationPeer.FromElement(this)?.InvalidatePeer();
            InvalidateMeasure();
            int request=++serial;
            double opacity=entering?.21:Opacity;
            double y=entering?-4.4:drift.Y;
            BeginAnimation(OpacityProperty,null);drift.BeginAnimation(TranslateTransform.YProperty,null);
            Opacity=opacity;drift.Y=y;
            if(!Animate){Opacity=1;drift.Y=0;return;}
            var settle=Travel(y,show?0:-4.6,show?209:Holding?216:169,show?Float:Dissolve,show?.24:0);
            settle.FillBehavior=FillBehavior.HoldEnd;
            var fade=Travel(opacity,show?1:0,show?158:154,Dissolve);
            fade.FillBehavior=FillBehavior.HoldEnd;
            settle.Completed+=(_,_)=>{
                if(serial!=request)return;
                Opacity=show?1:0;drift.Y=0;
                BeginAnimation(OpacityProperty,null);drift.BeginAnimation(TranslateTransform.YProperty,null);
                if(!show)done();
            };
            drift.BeginAnimation(TranslateTransform.YProperty,settle);
            BeginAnimation(OpacityProperty,fade);
            if(entering&&Child is Border{Child:StackPanel body}&&
               body.Children.OfType<Grid>().LastOrDefault() is {} hours){
                foreach(var column in hours.Children.OfType<StackPanel>()){
                    int index=Grid.GetColumn(column);
                    Arrival(column,4.6,187,.34,17+14*index);
                    if(column.Children[^1] is RainMeter meter)meter.Flow(index);
                }
            }
        }
    }

    ForecastSlot? forecast;
    TranslateTransform? weatherCredit;
    bool followingWeather;
    double forecastDepth;
    void ResetForecast(){
        followingWeather=false;forecast=null;weatherCredit=null;
        forecastDepth=0;
    }
    void FollowForecast(double y){
        if(!followingWeather)return;
        double depth=forecast?.Depth??forecastDepth;
        double shift=hourlyOpen?Math.Clamp(y,-depth,0):Math.Clamp(y,0,depth);
        if(weatherCredit!=null)weatherCredit.Y=shift;
        forecast?.Limit(shift+(hourlyOpen?depth:0));
    }
    void SettleForecast(){
        if(!followingWeather)return;
        followingWeather=false;
        if(weatherCredit!=null)weatherCredit.Y=0;
        forecast?.Settle();
    }

    static IslandList? ForecastViewport(FrameworkElement host){
        for(DependencyObject? current=host;current!=null;current=VisualTreeHelper.GetParent(current))
            if(current is IslandList{Tag:PanelScroll} list)return list;
        return null;
    }
    void QueueForecastFit(ForecastSlot slot){
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,()=>{
            if(closing||!hourlyOpen||forecast!=slot||!slot.IsLoaded||slot.ActualHeight<1||
               ForecastViewport(slot) is not {} viewport||viewport.ScrollableHeight<.1)return;
            // The strip is below the pointer. Never scroll beyond its lower
            // edge, or the pointer would escape the shared weather surface.
            var foot=slot.TranslatePoint(new Point(0,slot.ActualHeight),viewport).Y;
            double overflow=foot-viewport.ViewportHeight;
            viewport.RevealTo(viewport.VerticalOffset+Math.Max(0,overflow));
        });
    }
    void MeasureForecast(StackPanel area,long request){
        // Normally WPF propagates size changes on the next dispatcher turn.
        // Recalculate the affected branch once, then use only transforms.
        for(DependencyObject? node=area;node is UIElement element&&element!=page;
            node=VisualTreeHelper.GetParent(element))element.InvalidateMeasure();
        MeasureIsland(Animate,true,request,true);
    }
    void SetHourlyHover(bool value){
        if(closing||hourlyHost is not {} area||hourlyOpen==value||!CanRevealForecast||Current is not {} conditions)return;
        long request=Stopwatch.GetTimestamp();
        bool first=forecast==null;
        if(first){
            if(!value)return;
            forecast=new ForecastSlot(ForecastStrip(conditions));
            area.Children.Add(forecast);
        }
        var slot=forecast!;
        hourlyOpen=value;
        // Restore any excess scroll before releasing the strip's height.
        // Otherwise ScrollViewer clamps its offset in one frame on removal.
        slot.Holding=!value&&Animate&&ForecastViewport(area) is {} scroll&&
            scroll.RevealTo(Math.Min(scroll.VerticalOffset,Math.Max(0,scroll.ScrollableHeight-slot.Depth)));
        followingWeather=Animate&&!slot.Holding;
        if(slot.Holding)slot.Settle();
        void Remove(){
            if(forecast!=slot||hourlyOpen)return;
            area.Children.Remove(slot);
            forecast=null;hourlyUntil=null;
            if(slot.Holding)MeasureForecast(area,Stopwatch.GetTimestamp());
        }
        slot.Move(value,first,Remove);
        if(!Animate&&!value)Remove();
        MeasureForecast(area,request);
        forecastDepth=slot.Depth;
        if(footer!=null)FollowForecast(footer.Y);else SettleForecast();
    }
}
