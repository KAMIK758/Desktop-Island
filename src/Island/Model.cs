using System.Text.Json;
using System.Net.Http;
using System.Globalization;
using Windows.Devices.Geolocation;

namespace Island;

internal enum View { Home, Shelf, Clipboard, Tools, Settings, Location, Player, Messages, Wellness, History, QuietHours }
internal enum Mode { Weather, Codex, Music }
internal enum Desktop { Normal, Slim, Full, Moving }
internal enum Shape { Hidden, Bar, Compact, Peek, Panel, Alerts }

internal sealed record Place(string Label,double Lat,double Lon,bool Automatic=false)
{
    public static Place Create(string label,double lat,double lon,bool auto=false) =>
        new(label,Math.Round(lat,1),Math.Round(lon,1),auto);
}
internal sealed record Reading(Place Place,DateTimeOffset Time,int Code,int Degrees,bool Day)
{
    public WeatherHour[] Hourly {get;init;}=[];
    public bool Fresh(Place? place,DateTimeOffset now) => place==Place && Time<=now && now-Time < TimeSpan.FromHours(2);
    public string Temp => $"{Degrees}°C";
    public string Name => Code switch
    {
        0=>"晴",1=>"晴间多云",2=>"多云",3=>"阴",45 or 48=>"雾",51 or 53 or 55=>"毛毛雨",
        56 or 57 or 66 or 67=>"冻雨",61=>"小雨",63=>"中雨",65=>"大雨",71 or 77=>"小雪",
        73=>"中雪",75=>"大雪",80 or 81 or 82=>"阵雨",85 or 86=>"阵雪",95 or 96 or 99=>"雷雨",_=>"天气"
    };
}
internal sealed class Preferences
{
    public bool Dnd {get;set;}
    public bool SmartDisplays {get;set;}
    public bool WheelReturn {get;set;}
    public bool MusicQuota {get;set;}=true;
    public DateTimeOffset? QuietUntil {get;set;}
    public TimerSnapshot? SavedTimer {get;set;}
    public void SetQuiet(bool enabled,int minutes,DateTimeOffset now){
        Dnd=enabled;
        QuietUntil=enabled&&minutes is 15 or 30 or 60?now.AddMinutes(minutes):null;
    }
    public bool EndQuietIfDue(DateTimeOffset now){
        if(QuietUntil==null||now<QuietUntil&&Dnd)return false;
        QuietUntil=null;Dnd=false;
        return true;
    }
    public bool Body {get;set;}=true;
    public bool MessagesEnabled {get;set;}
    public bool Floating {get;set;}
    public int LightLevel {get;set;}=1;
    public bool BannerText {get;set;}
    public bool StretchEnabled {get;set;}=true;
    public bool WaterEnabled {get;set;}=true;
    public int StretchMinutes {get;set;}=50;
    public int WaterMinutes {get;set;}=60;
    public bool MaxSlim {get;set;}=true;
    public bool WeChatFallback {get;set;}=true;
    public bool MessageTipSeen {get;set;}
    public bool AskLocation {get;set;}=true;
    public int Hotkey {get;set;}
    public List<string> Launch {get;set;}=new();
    public Place? Place {get;set;}
    public Reading? Cached {get;set;}
    static string ConfigPath
    {
        get {
            try { return Path.Combine(Windows.Storage.ApplicationData.Current.LocalFolder.Path,"preferences.json"); }
            catch { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),"DesktopIsland","preferences.json"); }
        }
    }
    public static Preferences Load(string? sampleFile=null)
    {
        try {
            var p=JsonSerializer.Deserialize<Preferences>(File.ReadAllText(sampleFile??ConfigPath));
            if(p!=null && p.Launch!=null){ p.Hotkey=Math.Clamp(p.Hotkey,0,3);
                p.LightLevel=Math.Clamp(p.LightLevel,0,2);
                p.StretchMinutes=Math.Clamp(p.StretchMinutes,5,180);
                p.WaterMinutes=Math.Clamp(p.WaterMinutes,5,180);
                return p; }
        } catch {}
        return new();
    }
    public bool Save(string? sampleFile=null)
    {
        try {
            var path=sampleFile??ConfigPath;
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path+".new",JsonSerializer.Serialize(this));
            File.Move(path+".new",path,true);
            return true;
        }catch{return false;}
    }
}

internal sealed class WeatherService : IDisposable
{
    public static readonly Place[] Popular={
        new("北京",39.9,116.4),new("上海",31.2,121.5),new("广州",23.1,113.3),new("深圳",22.5,114.1),
        new("成都",30.7,104.1),new("重庆",29.6,106.6),new("杭州",30.3,120.2),new("武汉",30.6,114.3),
        new("西安",34.3,108.9),new("南京",32.1,118.8),new("天津",39.1,117.2),new("郑州",34.7,113.6),
        new("青岛",36.1,120.4),new("长沙",28.2,113.0),new("合肥",31.8,117.2),new("济南",36.7,117.0)
    };
    readonly HttpClient http=new(){Timeout=TimeSpan.FromSeconds(12),MaxResponseContentBufferSize=524288};
    public async Task<Place[]> Find(string q)
    {
        if(string.IsNullOrWhiteSpace(q))return Popular;
        q=q.Trim();
        var local=Popular.Where(p=>p.Label==q.TrimEnd('市')).ToList();
        try{
            var json=await http.GetStringAsync("https://geocoding-api.open-meteo.com/v1/search?language=zh&count=12&name="+Uri.EscapeDataString(q));
            using var doc=JsonDocument.Parse(json);
            if(doc.RootElement.TryGetProperty("results",out var results))
            foreach(var r in results.EnumerateArray()) {
                string Field(string n)=>r.TryGetProperty(n,out var s)?s.GetString()??"":"";
                var name=Field("name");
                var region=Field("admin1");
                if(region.TrimEnd('市')==name.TrimEnd('市')||region=="")region=Field("country");
                var place=Place.Create(name+(region.Length>0?" · "+region:""),r.GetProperty("latitude").GetDouble(),r.GetProperty("longitude").GetDouble());
                if(!local.Any(l=>l.Lat==place.Lat && l.Lon==place.Lon))local.Add(place);
            }
        }catch when(local.Count>0){}
        return local.ToArray();
    }
    public static async Task<Place?> Locate()
    {
        if(await Geolocator.RequestAccessAsync()!=GeolocationAccessStatus.Allowed)return null;
        var g=new Geolocator {DesiredAccuracy=PositionAccuracy.Default};
        var p=(await g.GetGeopositionAsync(TimeSpan.FromMinutes(15),TimeSpan.FromSeconds(15))).Coordinate.Point.Position;
        return Place.Create("当前位置",p.Latitude,p.Longitude,true);
    }
    public async Task<Reading> Fetch(Place p)
    {
        // Include the current hour plus enough look-ahead for two hours of offline cache.
        var url=FormattableString.Invariant($"https://api.open-meteo.com/v1/forecast?latitude={p.Lat:F1}&longitude={p.Lon:F1}&current=temperature_2m,weather_code,is_day&hourly=temperature_2m,weather_code,is_day,precipitation_probability&forecast_hours=8&timezone=auto&timeformat=unixtime");
        using var j=JsonDocument.Parse(await http.GetStringAsync(url));
        var r=j.RootElement.GetProperty("current");
        return new(p,DateTimeOffset.Now,r.GetProperty("weather_code").GetInt32(),
            (int)Math.Round(r.GetProperty("temperature_2m").GetDouble(),MidpointRounding.AwayFromZero),r.GetProperty("is_day").GetInt32()!=0)
            {Hourly=WeatherHour.Parse(j.RootElement)};
    }
    public void Dispose()=>http.Dispose();
}

internal sealed record TimerSnapshot(DateTimeOffset? End,long HeldMilliseconds);
internal sealed class Countdown
{
    public DateTimeOffset? End {get;private set;}
    TimeSpan held;
    public bool Active=>End.HasValue||held>TimeSpan.Zero;
    public TimerSnapshot? Snapshot()=>Active?new(End,(long)Math.Ceiling(held.TotalMilliseconds)):null;
    public void Restore(TimerSnapshot? saved,DateTimeOffset now){
        Stop();
        if(saved==null)return;
        if(saved.End is {} end){
            if(end>now&&end-now<=TimeSpan.FromMinutes(999)&&saved.HeldMilliseconds==0)End=end;
        }else if(saved.HeldMilliseconds is >0 and <=999*60000)
            held=TimeSpan.FromMilliseconds(saved.HeldMilliseconds);
    }
    public TimeSpan Left(DateTimeOffset now)=>End.HasValue?(End>now?End.Value-now:TimeSpan.Zero):held;
    public void Start(TimeSpan duration, DateTimeOffset now){ held=default; End=now+duration; }
    public void Toggle(DateTimeOffset now){
        if(End==null){ if(held>TimeSpan.Zero)Start(held,now); }
        else { held=Left(now); End=null; }
    }
    public bool Elapsed(DateTimeOffset now) {
        if(End==null||now<End)return false;
        Stop(); return true;
    }
    public void Stop(){End=null;held=default;}
    public string Display(DateTimeOffset now) {
        long seconds=(long)Math.Ceiling(Left(now).TotalSeconds);
        return $"{seconds/60:00}:{seconds%60:00}";
    }
}
internal sealed class Shelf
{
    public List<string> Files {get;}=new();
    public static bool Exists(string path)=>File.Exists(path)||Directory.Exists(path);
    public void Add(IEnumerable<string> files) {
        foreach(var f in files) if(Exists(f)&&!Files.Contains(f,StringComparer.OrdinalIgnoreCase))Files.Add(f);
    }
    public void Finish(IEnumerable<string> sent,System.Windows.DragDropEffects effect) {
        if(effect==System.Windows.DragDropEffects.Copy)foreach(var f in sent.ToArray())Files.Remove(f);
    }
}
internal enum ChatApp { WeChat, QQ }
[Flags] internal enum BreakType { None=0, Stretch=1, Water=2 }
internal enum LightKind { Off, Notification, Codex, Waiting, Completed, Timer, Wellness }
internal sealed record Notice(string Title,string Body,long Until,long Order,LightKind Light,int Count=1);
internal readonly record struct AlertCard(long Order,LightKind Light,Notice? Info=null,ChatNotice? Chat=null);
internal sealed record ChatNotice(ChatApp App,string Title,string Body,long Until,int Count,bool Generic,bool Demo,int LatestLength)
{
    public long Order {get;init;}
    public long Until {get;private set;}=Until;
    public void Postpone(long elapsed)=>Until+=elapsed;
    public string AppName=>App==ChatApp.QQ?"QQ":"微信";
    public string Sender=>Title.StartsWith(AppName+" · ",StringComparison.Ordinal)?Title[(AppName.Length+3)..]:AppName;
}
internal sealed record RecentNotice(long Order,DateTimeOffset Received,string Title,string Body,LightKind Light,ChatApp? App);
internal sealed class Logic
{
    public bool Quiet;
    public Notice? Status,TaskDone,TimerDone;
    public long CompletionUntil {get;private set;}
    public const int CompletionMs=3600;
    public const string CompletionTitle="Codex 任务完成";
    // A shared arrival order is independent of expiry, hover pauses and the
    // clock's resolution. Redrawing a screen cannot create a new arrival.
    long sequence,breakOrder,codexOrder;
    readonly List<RecentNotice> recent=new();
    public IReadOnlyList<RecentNotice> Recent=>recent;
    public void ClearHistory()=>recent.Clear();
    public void ForgetTasks(){
        recent.RemoveAll(m=>m.Light is LightKind.Completed or LightKind.Waiting);
        if(TaskDone?.Light==LightKind.Completed)TaskDone=null;
        if(Status?.Light==LightKind.Waiting)Status=null;
        CompletionUntil=codexOrder=0;
    }
    void Remember(long order,string title,string body,LightKind kind,ChatApp? app=null,bool update=false){
        // One row per delivery. A late body enriches an existing row, and can
        // never revive a previously cleared or evicted item.
        var entry=new RecentNotice(order,DateTimeOffset.Now,title,body,kind,app);
        if(update){
            int index=recent.FindIndex(old=>old.Order==order);
            if(index>=0)recent[index]=entry with{Received=recent[index].Received};
            return;
        }
        recent.Insert(0,entry);
        if(recent.Count>10)recent.RemoveAt(10);
    }
    public void WorkStarted()=>codexOrder=++sequence;
    public BreakType Reminder {get;private set;}
    long breakUntil;
    public const int ChatDuration=5000;
    readonly List<ChatNotice> messages=new();
    readonly Dictionary<ChatApp,long> pending=new();
    long? pausedAt;
    public bool Paused=>pausedAt!=null;
    public IReadOnlyList<ChatNotice> Messages=>messages;
    public ChatNotice? Message=>messages.FirstOrDefault();
    public IReadOnlyCollection<ChatApp> Pending=>pending.Keys;
    public bool HasChats=>messages.Count>0||pending.Count>0;
    public bool Alerts=>messages.Count>0||Status!=null||TaskDone!=null||TimerDone!=null||Reminder!=BreakType.None;
    public void ClearChats(){messages.Clear();pending.Clear();pausedAt=null;recent.RemoveAll(m=>m.App.HasValue);}
    public void Clear(){messages.Clear();pending.Clear();pausedAt=null;Status=TaskDone=TimerDone=null;Reminder=BreakType.None;CompletionUntil=codexOrder=0;}
    IEnumerable<AlertCard> Cards(){
        foreach(var message in messages)yield return new(message.Order,LightKind.Notification,Chat:message);
        if(Reminder!=BreakType.None)yield return new(breakOrder,LightKind.Wellness);
        if(TaskDone is {} task)yield return new(task.Order,task.Light,task);
        if(TimerDone is {} timer)yield return new(timer.Order,timer.Light,timer);
        if(Status is {} status)yield return new(status.Order,status.Light,status);
    }
    public IEnumerable<AlertCard> OrderedCards()=>Cards().OrderByDescending(c=>c.Order);
    public AlertCard CurrentCard=>Alerts?OrderedCards().First():default;
    public LightKind IdleLight(bool waiting,bool working){
        if(pending.Count>0&&(!(waiting||working)||pending.Values.Max()>codexOrder))return LightKind.Notification;
        return waiting?LightKind.Waiting:working?LightKind.Codex:LightKind.Off;
    }
    public long NextExpiry(){
        var next=Math.Min(Status?.Until??long.MaxValue,TaskDone?.Until??long.MaxValue);
        if(TimerDone!=null)next=Math.Min(next,TimerDone.Until);
        if(CompletionUntil!=0)next=Math.Min(next,CompletionUntil);
        if(Reminder!=BreakType.None)next=Math.Min(next,breakUntil);
        if(!Paused)foreach(var c in messages)next=Math.Min(next,c.Until);
        return next;
    }
    public void PauseChats(bool on,long now){
        if(on&&messages.Count>0){pausedAt??=now;return;}
        if(pausedAt is not long start)return;
        // Keep the same instance so a delayed toast can replace the flash hint.
        foreach(var message in messages)message.Postpone(Math.Max(0,now-start));
        pausedAt=null;
    }
    public bool Opened(ChatApp app){
        bool changed=pending.Remove(app);
        if(messages.RemoveAll(m=>m.App==app)!=0)changed=true;
        if(messages.Count==0)pausedAt=null;
        return changed;
    }
    public ChatNotice? Chat(string title,string body,long now,bool generic=false,bool demo=false,ChatNotice? replace=null){
        if(Quiet)return null;
        Expire(now);
        var app=title=="QQ"||title.StartsWith("QQ · ",StringComparison.Ordinal)?ChatApp.QQ:ChatApp.WeChat;
        int count=replace?.Count??1,latest=body.Length;
        if(replace!=null&&(replace.App!=app||!messages.Remove(replace)))return null;
        // The native toast or OCR may fill an earlier placeholder. Keep that
        // event's slot and lifetime instead of stealing a newer notification.
        long order=replace?.Order??++sequence;
        if(!demo){
            string individual=body;
            if(replace is {Count:>1}&&replace.LatestLength<replace.Body.Length){
                string suffix=replace.Body[replace.LatestLength..];
                if(body.EndsWith(suffix,StringComparison.Ordinal))individual=body[..^suffix.Length];
            }
            Remember(order,title,individual,LightKind.Notification,app,replace!=null);
        }
        long until=replace?.Until??((pausedAt??now)+ChatDuration);
        // An entry with no sender is not a contact. Never merge unrelated senders or apps.
        var known=title.Contains(" · ")&&!generic;
        int i=known?messages.FindIndex(m=>m.App==app&&m.Title==title&&!m.Generic&&m.Demo==demo):-1;
        if(i>=0){
            var prior=messages[i];messages.RemoveAt(i);
            count+=prior.Count;
            if(body.Length>0&&prior.Body.Length>0)body=prior.Order>order?prior.Body+"\n"+body:body+"\n"+prior.Body;
            if(prior.Order>order){order=prior.Order;until=prior.Until;latest=prior.LatestLength;}
        }
        var item=new ChatNotice(app,title,body,until,count,generic,demo,latest){Order=order};
        int position=messages.FindIndex(m=>m.Order<order);
        messages.Insert(position<0?messages.Count:position,item);
        return item;
    }
    public void Remind(BreakType kind,long now){
        if(Quiet||kind==BreakType.None)return;
        Expire(now);
        Reminder|=kind;breakUntil=now+9000;breakOrder=++sequence;
        Remember(breakOrder,BreakTitle(kind),"",LightKind.Wellness);
    }
    public static string BreakTitle(BreakType due)=>due switch{
        BreakType.Stretch=>"起身活动一下",BreakType.Water=>"休息一下，喝点水",_=>"起来走走，喝点水"
    };
    public void DismissBreak(BreakType kind)=>Reminder&=~kind;
    public void Notify(string title,string body,int channel,long now){
        if(Quiet)return;
        Expire(now);
        if(channel==0){Chat(title,body,now);return;}
        long order=++sequence;
        Remember(order,title,body,channel switch{3=>LightKind.Timer,4=>LightKind.Completed,5=>LightKind.Waiting,_=>LightKind.Off});
        if(channel==1)Status=new(title,body,now+2000,order,LightKind.Off);
        else if(channel==3)TimerDone=new(title,body,now+4000,order,LightKind.Timer);
        else if(channel==5){
            codexOrder=order;
            Status=new(title,body,now+4000,order,LightKind.Waiting);
        }else{
            bool completion=channel==4;
            TaskDone=new(title,body,now+4000,order,completion?LightKind.Completed:LightKind.Off,
                TaskDone?.Title==title?TaskDone.Count+1:1);
            CompletionUntil=completion?now+CompletionMs:0;
        }
    }
    public bool Expire(long now){
        bool dirty=false;
        if(!Paused)for(int i=messages.Count-1;i>=0;i--){
            var m=messages[i];if(m.Until>now)continue;
            if(!m.Demo)pending[m.App]=Math.Max(pending.GetValueOrDefault(m.App),m.Order);
            messages.RemoveAt(i);dirty=true;
        }
        if(Status?.Until<=now){Status=null;dirty=true;}
        if(TimerDone?.Until<=now){TimerDone=null;dirty=true;}
        if(CompletionUntil>0&&CompletionUntil<=now){CompletionUntil=0;dirty=true;}
        if(TaskDone?.Until<=now){TaskDone=null;dirty=true;}
        if(Reminder!=BreakType.None&&breakUntil<=now){Reminder=BreakType.None;dirty=true;}
        return dirty;
    }
    public static Mode Choose(bool music,bool app)=>music?Mode.Music:app?Mode.Codex:Mode.Weather;
    public Shape Select(Desktop d,bool open,bool peek){
        if(open)return Shape.Panel;
        if(peek&&d is not (Desktop.Full or Desktop.Moving))return Shape.Peek;
        if(Alerts&&!Quiet)return Shape.Alerts;
        return d switch {Desktop.Full or Desktop.Moving=>Shape.Hidden,Desktop.Slim=>Shape.Bar,_=>Shape.Compact};
    }
}
