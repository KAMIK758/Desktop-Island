using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Island;
internal partial class Notch
{
    // A marker is independent from the single active light. A chat, timer or song
    // can take the rim without clearing an unanswered request.
    readonly Border WaitingMarker=new(){
        Width=7,Height=7,Background=Amber,BorderBrush=Ink,BorderThickness=new(1),
        CornerRadius=new(5),IsHitTestVisible=false,VerticalAlignment=VerticalAlignment.Top,
        HorizontalAlignment=HorizontalAlignment.Right,Visibility=Visibility.Collapsed
    };
    void RefreshWaitingMarker(){
        bool slim=shape==Shape.Bar;
        WaitingMarker.Width=WaitingMarker.Height=slim?4:8;
        WaitingMarker.Margin=new Thickness(0,slim?1:6,slim?25:30,0);
        WaitingMarker.Visibility=agent.NeedsInput&&!logic.Quiet&&shape!=Shape.Hidden?Visibility.Visible:Visibility.Collapsed;
    }
    static Brush QuotaInk(string label,bool weekly){
        if(label.StartsWith("上次",StringComparison.Ordinal)||!label.EndsWith('%'))return Grey;
        int index=label.LastIndexOf(' ')+1;
        if(!double.TryParse(label[index..^1],NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out double remaining))return Grey;
        return remaining<10?Coral:remaining<20?Amber:weekly?Blue:Mint;
    }
    static string ResetIn(DateTimeOffset reset,DateTimeOffset now){
        var left=reset-now;
        if(left<=TimeSpan.Zero)return "等待刷新";
        if(left.TotalMinutes<1)return "不到1分钟后重置";
        long m=(long)Math.Ceiling(left.TotalMinutes);
        var period=m>=1440?$"{m/1440}天"+(m%1440>=60?$"{m/60%24}小时":""):
            m>=60?$"{m/60}小时"+(m%60>0?$"{m%60}分":""):$"{m}分钟";
        return period+"后重置";
    }
    static string DurationLabel(DateTimeOffset start,DateTimeOffset now,bool compact=false){
        var used=now-start;
        if(used<TimeSpan.Zero)return "—";
        if(compact)return used.TotalHours>=1?$"{(int)used.TotalHours}:{used.Minutes:00}:{used.Seconds:00}":$"{used.Minutes:00}:{used.Seconds:00}";
        return used.TotalHours>=1?$"{(int)used.TotalHours}小时{used.Minutes:00}分":$"{used.Minutes}分{used.Seconds:00}秒";
    }
    readonly List<(TextBlock Label,Func<DateTimeOffset,string> Value)> clocks=new();
    TextBlock ClockLabel(Func<DateTimeOffset,string> value,double size,Brush color,bool alignRight=false){
        var block=Text(value(DateTimeOffset.Now),size,color);
        if(alignRight)block.HorizontalAlignment=HorizontalAlignment.Right;
        clocks.Add((block,value));
        return block;
    }
    void UpdateClocks(DateTimeOffset now){
        foreach(var (label,value) in clocks){
            if(!label.IsVisible)continue;
            var fresh=value(now);
            if(label.Text!=fresh)label.Text=fresh;
        }
    }
    FrameworkElement QuotaPeriod(string? weekly,DateTimeOffset? reset){
        var label=Number(QuotaText(week:weekly),weekly==null?"quota":"week");
        if(reset is not {} time)return label;
        return Stack(label,Space(0,1),ClockLabel(now=>ResetIn(time,now),11,Grey,true));
    }
    string ActivityCounts(){
        var parts=new List<string>();
        if(agent.Executing>0)parts.Add($"{agent.Executing} 项执行中");
        if(agent.PromptCount>0)parts.Add($"{agent.PromptCount} 项等你处理");
        int other=agent.Titles.Length-agent.Executing-agent.PromptCount;
        if(other>0&&parts.Count>0)parts.Add($"另 {other} 项");
        return string.Join(" · ",parts);
    }
    FrameworkElement TaskCaption(string fallback){
        var states=ActivityCounts();
        if(agent.Activities.Length==1&&agent.Working&&agent.Activities[0].Started is {} begin)
            return ClockLabel(now=>"正在执行 · "+DurationLabel(begin,now),12,Grey);
        var caption=Text(states.Length>0?states:fallback,12,Grey);
        caption.TextWrapping=TextWrapping.Wrap;
        return caption;
    }
    FrameworkElement TaskRow(int index,string name){
        var title=Text(name,13.5,White,false,292);
        title.ToolTip=name;
        var list=Stack(title);
        if(index<agent.Activities.Length){
            var state=agent.Activities[index];
            var tone=state.Status==CodexState.InputStatus?Amber:Grey;
            FrameworkElement label=state.Started is {} start&&state.Status=="正在执行"?
                ClockLabel(now=>state.Status+"   ·   "+DurationLabel(start,now),11.5,tone):Text(state.Status,11.5,tone);
            list.Children.Add(MarginOf(label,0,2));
        }
        var number=Text($"{index+1:00}",12,Mint,true);
        number.VerticalAlignment=VerticalAlignment.Top;
        return MarginOf(Row(number,Space(12),list),0,3,0,5);
    }
}
