using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace Island;

internal sealed record WeatherHour(DateTimeOffset At,int Code,int Degrees,bool Day,int? Probability)
{
    // The API timestamps are UTC instants. Preserve the selected city's offset at
    // each forecast hour, even when the PC is elsewhere or a DST change occurs.
    internal static WeatherHour[] Parse(JsonElement root){
        if(!root.TryGetProperty("hourly",out var h)||h.ValueKind!=JsonValueKind.Object||
           !h.TryGetProperty("time",out var times)||times.ValueKind!=JsonValueKind.Array)return [];
        TimeZoneInfo? zone=null;
        if(root.TryGetProperty("timezone",out var tz)&&tz.ValueKind==JsonValueKind.String)
            TimeZoneInfo.TryFindSystemTimeZoneById(tz.GetString()!,out zone);
        int offset=0;
        if(root.TryGetProperty("utc_offset_seconds",out var utc)&&utc.ValueKind==JsonValueKind.Number&&
            utc.TryGetInt32(out var raw)&&raw is >=-50400 and <=50400&&raw%60==0)offset=raw;
        else if(zone==null)return [];
        int? Number(string name,int i,int min,int max){
            if(!h.TryGetProperty(name,out var a)||a.ValueKind!=JsonValueKind.Array||i>=a.GetArrayLength()||
               a[i].ValueKind!=JsonValueKind.Number||!a[i].TryGetDouble(out var value)||!(value>=min&&value<=max))return null;
            return (int)Math.Round(value,MidpointRounding.AwayFromZero);
        }
        var hours=new List<WeatherHour>(8);
        for(int i=0;i<Math.Min(times.GetArrayLength(),8);i++){
            if(times[i].ValueKind!=JsonValueKind.Number||!times[i].TryGetInt64(out long seconds)||
               seconds is <0 or >4102444800||Number("temperature_2m",i,-100,70) is not {} temp||
               Number("weather_code",i,0,99) is not {} code)continue;
            var t=DateTimeOffset.FromUnixTimeSeconds(seconds);
            var at=zone==null?t.ToOffset(TimeSpan.FromSeconds(offset)):TimeZoneInfo.ConvertTime(t,zone);
            var day=Number("is_day",i,0,1) is int indicator?indicator==1:at.Hour is >=6 and <18;
            hours.Add(new(at,code,temp,day,Number("precipitation_probability",i,0,100)));
        }
        return hours.ToArray();
    }

    // Values are for the hour ending at the label. Skip the current/past slots,
    // not simply the first element of the array (cached data can span midnight).
    internal static WeatherHour[] Upcoming(Reading reading,DateTimeOffset now)=>
        (reading.Hourly??[]).Where(h=>h!=null&&h.At>now&&h.At<=now.AddHours(4))
        .OrderBy(h=>h.At).DistinctBy(h=>h.At).Take(4).ToArray();
}

internal partial class Notch
{
    StackPanel? hourlyHost;
    DispatcherTimer? hourlyDelay;
    Shape hourlyShape;
    View hourlyView;
    Mode hourlyMode;
    bool hourlyOpen;
    DateTimeOffset? hourlyUntil;

    // The preview is read-only. Do not carry a pending dwell or an old
    // forecast across a panel dismissal, page switch or media transition.
    bool CanRevealForecast=>opened&&shape==Shape.Panel&&view is View.Home or View.Player;
    void ResetHourlyView(){
        hourlyDelay?.Stop();
        hourlyUntil=null;
        hourlyHost=null;
        if(shape!=hourlyShape||view!=hourlyView||mode!=hourlyMode||!CanRevealForecast||Current==null)
            hourlyOpen=false;
        hourlyShape=shape;hourlyView=view;hourlyMode=mode;
    }

    void FitHourlyView(bool alerts){
        if(!hourlyOpen||hourlyHost==null)return;
        // Leave room for the four-hour strip and for a notification scroller.
        // Keep the row's vertical shift smaller than the newly added strip.
        if(taskRows!=null)taskRows.MaxHeight=Math.Min(taskRows.MaxHeight,alerts?66:110);
        if(taskDetails!=null)taskDetails.MaxHeight=Math.Min(taskDetails.MaxHeight,alerts?49:71);
    }

    void TickHourlyView(){
        if(hourlyUntil is {} deadline&&DateTimeOffset.UtcNow>=deadline)Draw();
    }

    void SetHourlyHover(bool value){
        if(closing||hourlyHost==null||hourlyOpen==value||!CanRevealForecast)return;
        hourlyOpen=value;
        Draw();
        if(!value||!Animate||hourlyHost?.Children.Count!=2)return;
        // Let the forecast follow the moving bottom edge. Keep the summary
        // and its pointer target stationary throughout this reveal.
        var detail=hourlyHost.Children[1];
        var shift=new TranslateTransform();
        detail.RenderTransform=shift;
        var duration=TimeSpan.FromMilliseconds(172);
        detail.BeginAnimation(OpacityProperty,new DoubleAnimation(0,1,duration){
            EasingFunction=new SineEase{EasingMode=EasingMode.EaseInOut},FillBehavior=FillBehavior.Stop});
        shift.BeginAnimation(TranslateTransform.YProperty,new DoubleAnimation(-6,0,duration){
            EasingFunction=new CubicEase{EasingMode=EasingMode.EaseOut},FillBehavior=FillBehavior.Stop});
    }

    FrameworkElement ForecastOnHover(FrameworkElement summary,Reading weatherNow){
        // The entire row and revealed detail share a hit target, including the
        // space between columns. Only arm a one-shot when a boundary is crossed.
        var area=hourlyHost=Stack(summary);
        area.Background=Brushes.Transparent;
        if(!CanRevealForecast)return area;
        if(hourlyOpen)area.Children.Add(ForecastStrip(weatherNow));
        if(!HoverEnabled)return area;
        void CheckHover(object sender,RoutedEventArgs e){
            if(hourlyHost!=area||closing)return;
            hourlyDelay?.Stop();
            if(area.IsMouseOver==hourlyOpen)return;
            if(hourlyDelay==null){
                hourlyDelay=new DispatcherTimer{Interval=TimeSpan.FromMilliseconds(125)};
                hourlyDelay.Tick+=(_,_)=>{
                    hourlyDelay.Stop();
                    if(!closing&&CanRevealForecast&&hourlyHost is {} host&&host.IsLoaded&&!dragging&&!receivingDrop)
                        SetHourlyHover(host.IsMouseOver);
                };
            }
            hourlyDelay.Start();
        }
        area.MouseEnter+=CheckHover;
        area.MouseLeave+=CheckHover;
        area.Loaded+=CheckHover;
        return area;
    }

    FrameworkElement ForecastStrip(Reading reading){
        var now=DateTimeOffset.UtcNow;
        var hours=WeatherHour.Upcoming(reading,now);
        if(hours.Length==0)
            return MarginOf(Text(leader.weatherBusy?"正在更新逐小时预报…":"逐小时预报暂不可用",12,Grey),0,7);
        hourlyUntil=hours[0].At;
        var header=Split(Row(Text("逐小时预报",12,White,true),Space(7),
            Text(leader.offline?"离线缓存":"当地时间",11,Grey)),
            Row(Text("气温",11.5,Gold),Space(10),Text("降水概率",11.5,Blue)));
        var columns=new Grid();
        for(int i=0;i<hours.Length;i++){
            var h=hours[i];
            var future=reading with {Code=h.Code,Degrees=h.Degrees,Day=h.Day};
            string label=(h.At.Date>now.ToOffset(h.At.Offset).Date?"明天 ":"")+h.At.ToString("HH:mm");
            string probability=h.Probability is int value?value+"%":"—";
            var column=Stack(Center(Text(label,11.5,Grey)),Space(0,3),
                Center(Row(WeatherArt(future,18),Space(4),Text(future.Name,12,White,true))),Space(0,3),
                Center(Row(Text(h.Degrees+"°",13,Gold,true),Space(7),Text(probability,12,Blue,true))));
            columns.ColumnDefinitions.Add(new ColumnDefinition());
            Grid.SetColumn(column,i);
            columns.Children.Add(column);
            if(i>0){
                var rule=new Border{Background=Line,Width=1,HorizontalAlignment=HorizontalAlignment.Left,Margin=new Thickness(0,4,0,4)};
                Grid.SetColumn(rule,i);
                columns.Children.Add(rule);
            }
        }
        var box=Box(Stack(header,Space(0,6),columns),B("#141418"),12,9);
        box.Width=FullWidth;
        return MarginOf(box,0,8);
    }
}
