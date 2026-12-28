using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Island;

internal sealed class BreakTimers
{
    public long StretchLeft {get;private set;}
    public long WaterLeft {get;private set;}
    long last=-1;
    public void Reset(Preferences prefs,BreakType which,long snooze=0)
    {
        if((which&BreakType.Stretch)!=0)StretchLeft=snooze>0?snooze:prefs.StretchMinutes*60000L;
        if((which&BreakType.Water)!=0)WaterLeft=snooze>0?snooze:prefs.WaterMinutes*60000L;
    }
    public BreakType Step(Preferences prefs,long now,long idle)
    {
        const BreakType both=BreakType.Stretch|BreakType.Water;
        if(last<0){last=now;Reset(prefs,both);return BreakType.None;}
        long dt=now-last;last=now;
        if(dt<0||dt>=300000||idle>=300000){
            Reset(prefs,BreakType.Stretch);
            return BreakType.None;
        }
        if(prefs.Dnd)return BreakType.None;
        var due=BreakType.None;
        if(prefs.StretchEnabled&&(StretchLeft-=dt)<=0)due|=BreakType.Stretch;
        if(prefs.WaterEnabled&&(WaterLeft-=dt)<=0)due|=BreakType.Water;
        Reset(prefs,due);
        return due;
    }
}
internal partial class Notch
{
    [StructLayout(LayoutKind.Sequential)]struct LastInput {public uint size,time;}
    [DllImport("user32.dll")]static extern bool GetLastInputInfo(ref LastInput info);
    readonly BreakTimers breaks=new();
    TextBlock? stretchClock,waterClock;
    View wellnessBack=View.Settings;
    static long InactiveMs(){
        var input=new LastInput {size=8};
        return GetLastInputInfo(ref input)?unchecked((uint)Environment.TickCount-input.time):0;
    }
    void CheckBreaks(){
        var idle=InactiveMs();
        var due=breaks.Step(prefs,Now,idle);
        if(due!=BreakType.None){logic.Remind(due,Now);ShowNotices();}
        Each(n=>{if(n.opened&&n.view==View.Wellness)n.RefreshBreaks(idle);});
    }
    void RefreshBreaks(long idle){
        string Hint(bool enabled,long left)=>!enabled?"已关闭":prefs.Dnd?"勿扰中 · 已暂停":idle>=300000?"离开中 · 已暂停":
            $"约 {Math.Max(1,(long)Math.Ceiling(left/60000d))} 分钟后提醒";
        if(stretchClock!=null)stretchClock.Text=Hint(prefs.StretchEnabled,leader.breaks.StretchLeft);
        if(waterClock!=null)waterClock.Text=Hint(prefs.WaterEnabled,leader.breaks.WaterLeft);
    }
    void ShowWellness(){wellnessBack=view;Go(View.Wellness);}
    void ConfigureBreak(BreakType which,int change){
        bool sitting=which==BreakType.Stretch;
        if(change==0){
            if(sitting)prefs.StretchEnabled=!prefs.StretchEnabled;
            else prefs.WaterEnabled=!prefs.WaterEnabled;
        }else if(sitting)prefs.StretchMinutes=Math.Clamp(prefs.StretchMinutes+change,5,180);
        else prefs.WaterMinutes=Math.Clamp(prefs.WaterMinutes+change,5,180);
        leader.breaks.Reset(prefs,which);logic.DismissBreak(which);
        Save();Each(n=>n.Draw());leader.Schedule();
    }
    static FrameworkElement BreakIcon(bool stretch)=>stretch?Icon("\uE823",17,Mint):
        new System.Windows.Shapes.Path {
            Width=15,Height=18,Stroke=Blue,StrokeThickness=1.55,Stretch=Stretch.Uniform,
            Data=Geometry.Parse("M8,1 C6,4 1.5,8 1.5,11.5 A6.5,6.5 0 1 0 14.5,11.5 C14.5,8 10,4 8,1 Z M5,11 A3,3 0 0 0 8,14.5"),
            StrokeLineJoin=PenLineJoin.Round,VerticalAlignment=VerticalAlignment.Center};
    FrameworkElement WellnessPage(){
        Border Section(BreakType which){
            bool stretch=which==BreakType.Stretch;
            string title=stretch?"久坐提醒":"喝水提醒";
            var accent=stretch?Mint:Blue;
            var clock=Text("",12,Grey);
            if(stretch)stretchClock=clock;else waterClock=clock;
            bool enabled=stretch?prefs.StretchEnabled:prefs.WaterEnabled;
            int value=stretch?prefs.StretchMinutes:prefs.WaterMinutes;
            var toggle=Btn(Text(enabled?"已开启":"已关闭",12,enabled?Mint:Grey,true),()=>ConfigureBreak(which,0),enabled?Selection:Line,title,70,29);
            var heading=Split(Row(BreakIcon(stretch),Space(8),Text(title,14,White,true)),toggle);
            Button Adjust(int delta){
                var button=Symbol(delta>0?"\uE710":"\uE738",title+(delta>0?"增加":"减少")+" 5 分钟",()=>ConfigureBreak(which,delta),White,12,Line,27);
                button.IsEnabled=value+delta is >=5 and <=180;
                if(!button.IsEnabled)button.Opacity=.35;
                return button;
            }
            var unit=Text($"每 {value} 分钟",13,accent,true);unit.Width=94;unit.TextAlignment=TextAlignment.Center;
            return Box(Stack(heading,Space(0,8),Split(clock,Row(Adjust(-5),unit,Adjust(5)))),Muted,14,13);
        }
        var p=Stack(Section(BreakType.Stretch),Space(0,9),Section(BreakType.Water));
        RefreshBreaks(0);
        var hint=Text("连续 5 分钟没有操作会重计久坐时间、暂停喝水计时。勿扰期间都暂停，恢复后不补发。",12,Grey);
        hint.TextWrapping=TextWrapping.Wrap;hint.LineHeight=19;
        p.Children.Add(MarginOf(hint,2,10,2));
        return p;
    }
    FrameworkElement BreakNotice(){
        var due=logic.Reminder;
        void End(bool later){
            if(later)leader.breaks.Reset(prefs,due,600000);
            logic.DismissBreak(due);Each(n=>n.Draw(true,true));leader.Schedule();
        }
        var title=due switch {BreakType.Stretch=>"起身活动一下",BreakType.Water=>"休息一下，喝点水",_=>"起来走走，喝点水"};
        return Split(Row(BreakIcon(due!=BreakType.Water),Space(8),Text(title,13,White,true)),
            Row(Btn(Text("10 分钟后",12,Grey),()=>End(true),Muted,"稍后 10 分钟提醒",76,28),Space(6),
                Symbol("\uE73E","知道了",()=>End(false),Mint,14,Selection,28)));
    }
}
