using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Island;

internal partial class Notch
{
    void InstallHourlyFixture(){
        if(!test||prefs.Cached is not {} w)return;
        var now=DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(8));
        var start=new DateTimeOffset(now.Year,now.Month,now.Day,now.Hour,0,0,now.Offset);
        WeatherHour Point(int i,int code,int degrees,int probability){
            var at=start.AddHours(i);
            return new WeatherHour(at,code,degrees,at.Hour is >=6 and <18,probability);
        }
        prefs.Cached=w with{Hourly=[Point(1,2,18,10),Point(2,3,17,30),Point(3,61,16,75),Point(4,80,16,45)]};
    }
    void CheckHourlyWeather(CodexState sample,MediaInfo song,Action<string> log){
        void Check(bool ok,string title){
            if(!ok)throw new InvalidOperationException(title);
            log("OK Weather "+title);
        }
        static IEnumerable<DependencyObject> Elements(DependencyObject p){
            for(int i=0;i<VisualTreeHelper.GetChildrenCount(p);i++){
                var child=VisualTreeHelper.GetChild(p,i);
                yield return child;
                foreach(var c in Elements(child))yield return c;
            }
        }
        bool Has(string s)=>Elements(page).OfType<TextBlock>().Any(t=>t.Text==s&&t.ActualWidth>0);
        bool HitsHourly(double x,double y){
            if(hourlyHost is not {} area)return false;
            var p=area.TranslatePoint(new Point(x,y),this);
            return OnIsland(p)&&InputHitTest(p) is DependencyObject target&&(target==area||area.IsAncestorOf(target));
        }
        void Redraw(){
            Draw(false);UpdateLayout();
            if(content.ActualWidth>shell.ActualWidth+2||content.ActualHeight>shell.ActualHeight+2||shell.ActualHeight+lift.Y>Height+1)
                throw new Exception($"Weather overflow {shape} / {view} {content.ActualWidth}x{content.ActualHeight}");
        }
        var cached=prefs.Cached!;
        var prior=agent;
        var previousMedia=media;
        var time=new DateTimeOffset(2026,12,26,23,0,0,TimeSpan.FromHours(8));
        var values=Enumerable.Range(0,8).Select(i=>time.AddHours(i).ToUnixTimeSeconds()).ToArray();
        var data=JsonSerializer.SerializeToElement(new {
            timezone="Asia/Shanghai",utc_offset_seconds=28800,
            hourly=new {
                time=values,
                temperature_2m=new[]{-4,-3.5,-3,-2,-1,0,1,2},
                weather_code=new[]{2,71,0,3,80,45,61,2},
                is_day=new[]{0,0,0,0,0,0,0,1},
                precipitation_probability=new int?[]{80,null,0,100,101,23}
            }
        });
        var hours=WeatherHour.Parse(data);
        Check(hours.Length==8&&hours[1].At.Day==27&&hours[1].At.Hour==0&&hours[1].Degrees==-4,"city midnight and signed rounding");
        Check(hours[1].Probability==null&&hours[2].Probability==0&&hours[3].Probability==100&&hours[4].Probability==null&&
              hours[7].Probability==null,"zero and missing precipitation are distinct");
        var roundtrip=JsonSerializer.Deserialize<Reading>(JsonSerializer.Serialize(cached with{Hourly=hours}))!;
        var upcoming=WeatherHour.Upcoming(roundtrip,time.AddMinutes(40));
        Check(upcoming.Length==4&&upcoming[0]==hours[1]&&upcoming[^1]==hours[4],"four future city hours after cache roundtrip");
        Check(WeatherHour.Upcoming(roundtrip,time.AddHours(2))[0]==hours[3],"cached past hours skipped");
        Check(WeatherHour.Parse(JsonSerializer.SerializeToElement(new {hourly=new {time=values,weather_code="bad"}})).Length==0,
            "current weather survives unavailable forecast");
        try{
            InstallHourlyFixture();
            peek=true;Redraw();
            SetHourlyHover(true);Redraw();
            Check(!Has("降水概率")&&!hourlyOpen&&Has("18°C")&&!Has(prefs.Place!.Label),"weather-only preview stays compact");
            Open(View.Home);Redraw();
            Check(!Has("降水概率")&&!hourlyOpen&&hourlyHost!=null,"weather home waits for hover");
            SetHourlyHover(true);Redraw();
            Check(Has("降水概率")&&Has("10%")&&Has("75%")&&Has("阵雨")&&Has("18°C"),"standalone weather panel hover");
            Collapse();Agent(sample);peek=true;Redraw();
            Check(!Has("降水概率")&&hourlyHost!=null,"combined preview compact before weather hover");
            Check(HitsHourly(170,12),"weather row includes its empty center");
            SetHourlyHover(true);Redraw();
            Check(!Has("降水概率")&&Has("18°C")&&!hourlyOpen&&!Has(prefs.Place!.Label),"Codex preview ignores delayed hover");
            Open(View.Home);Redraw();
            Check(!hourlyOpen&&!Has("75%")&&Has(prefs.Place!.Label),"panel restores city but not a preview timer");
            SetHourlyHover(true);Redraw();
            Check(Has("降水概率")&&Has("75%")&&Has(sample.Titles[0])&&Has(sample.Quota),"panel forecast alongside task and quota");
            Check(Enumerable.Range(1,(int)hourlyHost!.ActualHeight-3).All(y=>HitsHourly(173,y))&&
                Enumerable.Range(0,4).All(i=>HitsHourly(40+i*84,hourlyHost.ActualHeight-12)),
                "continuous hit surface from summary through all four columns");
            SetHourlyHover(false);Redraw();Check(!Has("降水概率"),"mouse leave collapses forecast");
            Collapse();peek=true;Music(song);Redraw();SetHourlyHover(true);Redraw();
            Check(Has(song.Title)&&!Has("75%")&&Has(sample.Titles[0])&&Has("18°C"),"music preview keeps current conditions without forecast");
            Open(View.Home);Redraw();SetHourlyHover(true);Redraw();
            Check(Has(song.Title)&&Has("45%"),"music panel");
            Go(View.Tools);Redraw();Go(View.Player);Redraw();
            Check(!hourlyOpen&&!Has("75%"),"switching tabs clears forecast");
            SetHourlyHover(true);Redraw();Check(Has("75%"),"player forecast after hover");
            Go(View.Home);Redraw();
            Music(song with {Playing=false});Agent(sample with{Titles=Enumerable.Repeat("示例任务",12).ToArray(),
                QuotaDetail=string.Join("\n",Enumerable.Repeat("额度详情",8))});
            Redraw();SetHourlyHover(true);Redraw();
            Check(Has("75%")&&Has(song.Title),"long tasks and paused song");
            logic.Chat("微信 · 示例","测试",Now);Redraw();
            Check(Has("75%")&&notices.Child!=null,"forecast and notification fit together");
            logic.Clear();prefs.Cached=cached;Redraw();
            Check(Has("逐小时预报暂不可用")&&Has("18°C"),"older cache preserves current temperature");
            Collapse();Redraw();Check(hourlyHost==null&&!hourlyOpen&&hourlyUntil==null,"no forecast timer while compact");
        }finally{
            prefs.Cached=cached;logic.Clear();Collapse();Music(previousMedia);Agent(prior);Draw(false);UpdateLayout();
        }
    }
}
