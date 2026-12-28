using System;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Media;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Threading.Tasks;

static partial class Integration
{
    static async Task WellnessProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)return;
        int muted=0,staticClock=0,staticUnit=0,regions=0,miss=0,stale=0,clips=0,cards=0;
        var peers=CurrentWindows(main);
        var logic=Get(main,"logic");
        var intervals=Get(main,"breaks");
        var prefs=Get(main,"prefs");
        var wellness=Enum.Parse(a.GetType("Island.View")!,"Wellness");
        void Configure(int first,int second){
            foreach(var pair in new[]{("Stretch",first),("Water",second)}){
                prefs.GetType().GetProperty(pair.Item1+"Enabled",Access)!.SetValue(prefs,true);
                prefs.GetType().GetProperty(pair.Item1+"Minutes",Access)!.SetValue(prefs,pair.Item2);
            }
        }
        void Clock(int mins){
            foreach(string name in new[]{"StretchLeft","WaterLeft"})intervals.GetType().GetProperty(name,Access)!.SetValue(intervals,mins*60000L);
        }
        string[] labels={"久坐提醒","喝水提醒","久坐提醒增加 5 分钟","喝水提醒减少 5 分钟"};
        foreach(bool pill in new[]{true,false}){
            stage("calm",pill,true);
            Clock(30);Configure(25,120);
            foreach(var n in peers){
                set(n,"opened",true);set(n,"view",wellness);Call(n,"Draw",false,false);n.UpdateLayout();
            }
            await RenderTurn(main,130);
            Clock(29);
            foreach(var n in peers){
                Call(n,"RefreshBreaks",0L);n.UpdateLayout();
                foreach(string key in new[]{"stretchClock","waterClock"}){
                    var t=(TextBlock)Get(n,key);
                    if(!t.Text.Contains("29")||t.Clip==null)staticClock++;
                }
            }
            foreach(int val in new[]{30,95,100,5,10,105,175,60}){
                Configure(val,185-val);
                foreach(var n in peers){
                    var page=(Border)Get(n,"page");
                    Point Centre(Button b)=>b.TranslatePoint(new Point(b.ActualWidth*.5,b.ActualHeight*.5),n);
                    Button Find(string name)=>Nodes(page).OfType<Button>().Single(b=>AutomationProperties.GetName(b)==name);
                    var targets=labels.Select(k=>Centre(Find(k))).ToArray();
                    Call(n,"Draw",true,false);n.UpdateLayout();
                    for(int j=0;j<labels.Length;j++){
                        var b=Find(labels[j]);regions++;
                        if((targets[j]-Centre(b)).Length>.6)miss++;
                    }
                    var units=Nodes(page).OfType<TextBlock>().Where(t=>t.Text.StartsWith("每 ")&&t.Text.EndsWith(" 分钟")).ToArray();
                    if(units.Length!=2||units.Any(t=>t.Clip==null))staticUnit++;
                }
                await RenderTurn(main,47);
            }
            await RenderTurn(main,312);
            foreach(var n in peers){
                if(Nodes((Border)Get(n,"page")).OfType<TextBlock>().Any(t=>t.Text.StartsWith("每 ")&&t.Clip!=null))stale++;
            }
            foreach(int mask in new[]{1,2,3}){
                stage("calm",pill,true);
                Call(logic,"Remind",Enum.ToObject(a.GetType("Island.BreakType")!,mask),Environment.TickCount64);
                Call(main,"ShowNotices");
                foreach(var n in peers){
                    n.UpdateLayout();cards++;
                    var badgeRows=Nodes((Border)Get(n,"notices")).OfType<FrameworkElement>().Where(k=>k.GetType().Name=="ReminderGlyph").ToArray();
                    if(badgeRows.Length!=(mask==3?2:1)||badgeRows.Any(g=>g.IsHitTestVisible||g.RenderTransform.Value.IsIdentity))muted++;
                }
                await RenderTurn(main,470);
                foreach(var n in peers){
                    var host=(Border)Get(n,"notices");
                    var b=Nodes(host).OfType<Button>().Single(b=>AutomationProperties.GetName(b)=="知道了");
                    Point spot=b.TranslatePoint(new Point(13,13),n);
                    if(n.InputHitTest(spot) is not DependencyObject d||d!=b&&!b.IsAncestorOf(d))miss++;
                    foreach(var mark in Nodes(host).OfType<FrameworkElement>().Where(k=>k.GetType().Name=="ReminderGlyph"))
                        if(!mark.RenderTransform.Value.IsIdentity)stale++;
                    foreach(var label in Nodes(host).OfType<TextBlock>().Where(t=>t.Text.Contains("喝点水")||t.Text.Contains("起身")))
                        if(label.DesiredSize.Width>label.ActualWidth+1.5)clips++;
                }
            }
        }
        Log($"WELLNESS cards={cards} staticMarks={muted} staticClocks={staticClock} staticUnits={staticUnit} buttons={regions} missed={miss} stale={stale} clipped={clips}");
        Yes(cards>0&&muted+staticClock+staticUnit==0,"both habit symbols respond and minute columns roll through changes");
        Yes(regions>0&&miss+stale+clips==0,"gesture targets fixed, notice actions available, full labels and no leftover effects");
    }
}
