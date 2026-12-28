using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Island;
internal partial class Notch
{
    // Fetch live values only after a dwell. No task text is attached to the
    // inactive tooltip, and the host button keeps its normal activation path.
    static void DetailTip(FrameworkElement target,Func<FrameworkElement> build){
        var tip=new ToolTip{FontFamily=uiFamily,Placement=PlacementMode.Bottom,VerticalOffset=7,
            PlacementTarget=target,HasDropShadow=false,Background=Brushes.Transparent,
            BorderThickness=new(0),Padding=new(0),IsHitTestVisible=false,Focusable=false};
        tip.Opened+=(_,_)=>{
            var card=new Border{Child=build(),Padding=new(13,10,13,11),
                CornerRadius=new(12),Background=B("#111216"),BorderBrush=Line,BorderThickness=new(1)};
            tip.Content=card;
            Arrival(card,-3.2,168,.46);
        };
        tip.Closed+=(_,_)=>tip.Content=null;
        target.Unloaded+=(_,_)=>{if(tip.IsOpen)tip.IsOpen=false;};
        ToolTipService.SetInitialShowDelay(target,320);
        ToolTipService.SetBetweenShowDelay(target,60);
        ToolTipService.SetShowDuration(target,8000);
        target.ToolTip=tip;
    }
    FrameworkElement QuotaTip(){
        var rows=Stack();
        void Period(string source,DateTimeOffset? reset,bool weekly){
            if(rows.Children.Count!=0)rows.Children.Add(Divider());
            var line=Text(source,13,QuotaInk(source,weekly),true);
            if(reset is {} local){
                var stamp=local.LocalDateTime.ToString("MM/dd HH:mm");
                var tail=local>DateTimeOffset.Now?stamp+" 重置":"等待新额度";
                rows.Children.Add(Split(MarginOf(line,0,0,14),Text(tail,12,Grey)));
            }else rows.Children.Add(line);
        }
        Period(Quota,agent.QuotaReset,false);
        if(agent.WeekQuota is {Length:>0} week)Period(week,agent.WeekReset,true);
        return rows;
    }
    FrameworkElement TaskTip(){
        var rows=Stack();
        var now=DateTimeOffset.Now;
        int count=agent.Connected?agent.Titles.Length:0;
        if(count==0)return Text(TaskLabel,13,Grey);
        for(int i=0;i<Math.Min(count,3);i++){
            if(i!=0)rows.Children.Add(Divider());
            var state=agent.Activities.ElementAtOrDefault(i);
            string status=state?.Status??agent.Status;
            var label=Text(agent.Titles[i],13,White,true,282);
            label.TextWrapping=TextWrapping.Wrap;label.MaxHeight=42;
            rows.Children.Add(label);
            if(state?.Started is {} start&&start<=now)status+="  ·  "+DurationLabel(start,now);
            rows.Children.Add(MarginOf(Text(status,12,status.StartsWith(CodexState.InputStatus)?Amber:Mint),0,3));
        }
        if(count>3)rows.Children.Add(MarginOf(Text($"另有 {count-3} 项任务",11.5,Grey),0,6));
        return rows;
    }
}
