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
    string BreakHint(bool stretch,long idle){
        bool enabled=stretch?prefs.StretchEnabled:prefs.WaterEnabled;
        long left=stretch?leader.breaks.StretchLeft:leader.breaks.WaterLeft;
        return !enabled?"已关闭":prefs.Dnd?"勿扰中 · 已暂停":idle>=300000?"离开中 · 已暂停":
            $"约 {Math.Max(1,(long)Math.Ceiling(left/60000d))} 分钟后提醒";
    }
    void RefreshBreaks(long idle){
        if(stretchClock!=null)SetNumber(stretchClock,"stretch.remaining",BreakHint(true,idle));
        if(waterClock!=null)SetNumber(waterClock,"water.remaining",BreakHint(false,idle));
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
    // Vector marks at native scale. Only the artwork moves, never the
    // action to its right. No loops when the reminder is left on screen.
    sealed class ReminderGlyph : Canvas
    {
        readonly bool sitting;
        static Geometry Form(string data){
            var g=Geometry.Parse(data);g.Freeze();return g;
        }
        static readonly Geometry Arms=Form("M1.8,3.3 Q3.75,8.2 9,8.2 Q14.25,8.2 16.2,3.3");
        static readonly Geometry Legs=Form("M9,8.3 L9,11.3 M4.9,16.6 L9,11.3 L13.1,16.6");
        static readonly Geometry Head=Form("M6.95,3.7 A2.05,2.05 0 1 0 11.05,3.7 A2.05,2.05 0 1 0 6.95,3.7 Z");
        static readonly Geometry DropOutline=Form("M9,1.15 C7.45,4.3 3,7.75 3,11.05 A6,5.9 0 0 0 15,11.05 C15,7.65 10.65,4.25 9,1.15 Z");
        static readonly Geometry Shine=Form("M5.94,11.28 Q6.04,13.42 8.04,13.91");
        public ReminderGlyph(bool stretch){
            Width=Height=18;
            VerticalAlignment=VerticalAlignment.Center;
            IsHitTestVisible=false;sitting=stretch;
            var color=sitting?Mint:Blue;
            void Draw(Geometry data,double thickness){
                Children.Add(new System.Windows.Shapes.Path{Data=data,Width=18,Height=18,
                    Stroke=thickness>0?color:null,Fill=thickness==0?color:null,StrokeThickness=thickness,
                    StrokeLineJoin=PenLineJoin.Round,StrokeStartLineCap=PenLineCap.Round,StrokeEndLineCap=PenLineCap.Round});
            }
            if(sitting){Draw(Legs,1.73);Draw(Head,0);Draw(Arms,1.72);}
            else {Draw(DropOutline,1.6);Draw(Shine,1.47);}
        }
        public void Greet(int delay){
            var size=new ScaleTransform(1,1,9,16.6);
            var lift=new TranslateTransform();
            RenderTransform=new TransformGroup{Children={size,lift}};
            if(sitting){
                BeginCue(size,ScaleTransform.ScaleYProperty,Travel(.78,1,303,Land,.069,delay));
                var elbows=new ScaleTransform(1,1,9,8.2);
                Children[2].RenderTransform=elbows;
                BeginCue(elbows,ScaleTransform.ScaleYProperty,Travel(.12,1,327,Float,.138,delay+28));
            }else{
                BeginCue(size,ScaleTransform.ScaleXProperty,Travel(.82,1,253,Float,.08,delay));
                BeginCue(size,ScaleTransform.ScaleYProperty,Travel(.94,1,307,Land,-.077,delay));
                BeginCue(lift,TranslateTransform.YProperty,Travel(-3.2,0,276,Float,.9,delay));
            }
        }
    }
    static void GreetReminder(UIElement first){
        if(first is not Grid grid||grid.Children.Count==0||grid.Children[0] is not StackPanel row)return;
        int stagger=0;
        foreach(var mark in row.Children.OfType<ReminderGlyph>()){
            mark.Greet(stagger);stagger+=45;
        }
    }
    static FrameworkElement BreakIcon(bool stretch)=>new ReminderGlyph(stretch);
    FrameworkElement WellnessPage(){
        Border Section(BreakType which){
            bool stretch=which==BreakType.Stretch;
            string title=stretch?"久坐提醒":"喝水提醒";
            var accent=stretch?Mint:Blue;
            string key=stretch?"stretch":"water";
            var clock=Text(BreakHint(stretch,0),12,Grey);
            if(stretch)stretchClock=clock;else waterClock=clock;
            bool enabled=stretch?prefs.StretchEnabled:prefs.WaterEnabled;
            int value=stretch?prefs.StretchMinutes:prefs.WaterMinutes;
            var toggle=Btn(RefreshInk(Text(enabled?"已开启":"已关闭",12,enabled?Mint:Grey,true),key+".enabled"),()=>ConfigureBreak(which,0),enabled?Selection:Line,title,70,29);
            var heading=Split(Row(BreakIcon(stretch),Space(8),Text(title,14,White,true)),toggle);
            Button Adjust(int delta){
                var button=Symbol(delta>0?"\uE710":"\uE738",title+(delta>0?"增加":"减少")+" 5 分钟",()=>ConfigureBreak(which,delta),White,12,Line,27);
                button.IsEnabled=value+delta is >=5 and <=180;
                if(!button.IsEnabled)button.Opacity=.35;
                return button;
            }
            var unit=Text($"每 {value} 分钟",13,accent,true);unit.Width=94;unit.TextAlignment=TextAlignment.Center;
            var choices=Row(Adjust(-5),Number(unit,key+".minutes"),Adjust(5));
            return Box(Stack(heading,Space(0,8),Split(Number(clock,key+".remaining"),choices)),Muted,14,13);
        }
        var p=Stack(Section(BreakType.Stretch),Space(0,9),Section(BreakType.Water));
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
        var title=Logic.BreakTitle(due);
        var headline=Row();
        if((due&BreakType.Stretch)!=0)headline.Children.Add(BreakIcon(true));
        if((due&BreakType.Water)!=0){
            if(headline.Children.Count>0)headline.Children.Add(Space(3));
            headline.Children.Add(BreakIcon(false));
        }
        headline.Children.Add(Space(8));headline.Children.Add(Text(title,13,White,true));
        return Split(headline,
            Row(Btn(Text("10 分钟后",12,Grey),()=>End(true),Muted,"稍后 10 分钟提醒",76,28),Space(6),
                Symbol("\uE73E","知道了",()=>End(false),Mint,14,Selection,28)));
    }
}
