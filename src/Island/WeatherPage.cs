using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
namespace Island;
internal partial class Notch
{
    DateTimeOffset nextRefresh=DateTimeOffset.MaxValue;
    bool weatherBusy,locating,offline;
    int weatherRequest,searchId;
    string cityQuery="",cityNotice="";
    Place[]? matches;
    Reading? Current=>prefs.Cached?.Fresh(prefs.Place,DateTimeOffset.Now)==true?prefs.Cached:null;
    void WeatherChanged(){
        Each(n=>{if(n.SummaryVisible||(n.opened?n.view==View.Location:!n.peek&&n.mode==Mode.Weather))n.RefreshSummary();});
    }
    void SetPlace(Place p){
        leader.weatherRequest++;searchId++;leader.weatherBusy=false;leader.offline=false;
        prefs.AskLocation=false;prefs.Place=p;prefs.Cached=null;
        cityNotice="";cityQuery="";matches=null;
        Save();
        WeatherChanged();_=leader.RefreshWeather();
    }
    async Task RefreshWeather(){
        if(leader!=this){await leader.RefreshWeather();return;}
        if(test||closing||weatherBusy||prefs.Place is not {} p)return;
        int req=++weatherRequest;
        weatherBusy=true;WeatherChanged();
        try {
            var w=await weather.Fetch(p);
            if(req==weatherRequest&&!closing){prefs.Cached=w;offline=false;Save();}
        }catch{if(req==weatherRequest)offline=true;}
        finally{
            if(req==weatherRequest&&!closing){
                nextRefresh=DateTimeOffset.Now.AddMinutes(offline?5:30);
                weatherBusy=false;WeatherChanged();
            }
        }
    }
    async void Locate(){
        if(test||locating)return;
        modal=true;locating=true;prefs.AskLocation=false;Save();
        cityNotice="正在获取一次位置…";Draw();
        try {
            var p=await WeatherService.Locate();
            if(p==null)cityNotice="未获定位权限，可以在下方搜索城市。";
            else SetPlace(p);
        }catch{cityNotice="无法定位，请手动选择城市。";}
        finally{locating=false;modal=false;WeatherChanged();}
    }
    async void Search(){
        var q=cityQuery.Trim();int id=++searchId;
        cityNotice="正在查找…";matches=[];Draw();
        try{
            var places=await weather.Find(q);
            if(id!=searchId)return;
            matches=places;
            cityNotice=matches.Length==0?"没有找到，试试省略市、县等后缀。":"";
        }catch{if(id==searchId)cityNotice="搜索暂不可用，请稍后重试或选常用城市。";}
        if(opened&&view==View.Location&&id==searchId)Draw();
    }
    FrameworkElement WeatherSummary(bool interactive)
    {
        var w=Current;
        var lead=Row(WeatherArt(w,24,interactive),Space(9),RefreshInk(Text(WeatherLabel,13,White,true),"sky"));
        var details=Row(SharedPart(Part.Sky,lead));
        if(!interactive&&w!=null)
            return ForecastOnHover(Split(details,PreviewTemperature(w,15)),w);
        if(w!=null){
            details.Children.Add(Space(9));
            details.Children.Add(SharedPart(Part.Degrees,Temperature(w,15)));
        }
        if(leader.weatherBusy||leader.offline&&w!=null)
            details.Children.Add(MarginOf(Text(leader.weatherBusy?"刷新中":"离线缓存",11.5,Grey),9));
        var city=Text(prefs.Place?.Label??"点击选择城市",12.5,Grey);
        city.TextAlignment=TextAlignment.Right;
        FrameworkElement row=city;
        if(!interactive)row=Split(city,MarginOf(SnipButton(),8));
        if(interactive){
            if(prefs.Place==null)return Split(details,Btn(Text("选择城市",12,Gold),()=>Go(View.Location),Muted));
            city.ToolTip=prefs.Place.Label;
            row=Split(city,MarginOf(Symbol("\uE72C","刷新天气",async()=>await RefreshWeather(),Grey,14,Muted,27),9));
        }
        var summary=Split(MarginOf(details,0,0,12),row,fitStart:true);
        return w==null?summary:ForecastOnHover(summary,w);
    }
    FrameworkElement WeatherPage()
    {
        if(prefs.Place==null){
            var empty=Stack(Text("先选一个天气位置",18,White,true),Space(0,6),Text("仅查询一次位置，天气服务接收约 0.1° 精度的坐标。",12,Grey),
                Space(0,13),Row(Btn(Text(locating?"定位中…":"使用当前位置",13,Ink,true),Locate,Mint,null,170,35),Space(12),Btn("手动选城市",()=>Go(View.Location),Muted,null,170,35)));
            if(cityNotice!="")empty.Children.Add(MarginOf(Text(cityNotice,12,Orange),0,8));
            if(media is {Playing:false})empty.Children.Add(ResumeRow());
            return empty;
        }
        var w=Current;
        var subtitle=leader.weatherBusy?"正在刷新…":w==null?"暂时无法获取天气":$"{(leader.offline?"离线缓存":"更新于")}  {w.Time.LocalDateTime:HH:mm}";
        var info=Stack(Split(Row(SharedPart(Part.Sky,WeatherArt(w,54,true)),Space(12),Stack(Text(prefs.Place.Label,16,White,true,164),Space(0,3),SharedPart(Part.Conditions,RefreshInk(Text(WeatherLabel,13,Grey),"sky")))),SharedPart(Part.Degrees,Temperature(w,33))),
            MarginOf(Split(Text(subtitle,12,Grey),Row(Symbol("\uE72C","刷新天气",async()=>await RefreshWeather(),Grey,14),Space(5),Btn(Text("更换地点",12),()=>Go(View.Location),Muted))),0,8));
        var p=Stack(w==null?info:ForecastOnHover(info,w));
        var caption=Stack(Credit());
        caption.RenderTransform=weatherCredit=new TranslateTransform();
        if(media is {Playing:false})caption.Children.Add(ResumeRow());
        p.Children.Add(caption);
        return p;
    }
    FrameworkElement Credit(){
        var b=Btn(Text("天气  Open-Meteo   ·   城市  GeoNames   ↗",11.5,Dim),()=>Launch("https://open-meteo.com/"),null,"数据来源",double.NaN,23);
        b.Padding=new(0);b.HorizontalAlignment=HorizontalAlignment.Left;return b;
    }
    FrameworkElement LocationPage(){
        var q=Input(cityQuery,270,50);
        q.TextChanged+=(_,_)=>cityQuery=q.Text;
        q.KeyDown+=(_,e)=>{if(e.Key==Key.Enter){e.Handled=true;Search();}};
        var p=Stack(Split(Stack(Text(prefs.Place?.Label??"尚未选择",15,White,true,190),Space(0,3),Text(Current is {} w?w.Name+"  "+w.Temp:WeatherLabel,12,Gold)),Btn(Text(locating?"定位中…":prefs.AskLocation?"使用当前位置":"重新定位",13,Mint),Locate,Selection)),Space(0,10),
            Text("定位坐标仅保留一位小数，选定后各屏幕同步。",12,Grey),Space(0,7),
            Row(q,Space(9),Btn(Text("搜索",13,Ink,true),Search,Mint,null,73,32)),Space(0,8));
        if(cityNotice!="")p.Children.Add(MarginOf(Text(cityNotice,12,Orange),0,0,0,6));
        var cities=new WrapPanel{Width=336};
        var options=matches is {Length:>0}?matches:WeatherService.Popular;
        bool popular=options==WeatherService.Popular;
        foreach(var city in options){
            var button=Btn(Text(city.Label,12.5,White,false,popular?70:314),()=>SetPlace(city),Muted,city.Label,popular?78:328,29);
            cities.Children.Add(MarginOf(button,0,3,5,3));
        }
        p.Children.Add(Scroll(cities,141));p.Children.Add(Credit());return p;
    }
}
