using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// This is an in-process, offscreen renderer. It only samples a synthetic
// Notch in test mode; no desktop readback, input injection or live APIs.
static partial class Integration
{
    static ImageSource CoverScene(bool twilight){
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            Color Hue(string s)=>(Color)ColorConverter.ConvertFromString(s);
            Brush Tone(string s)=>new SolidColorBrush(Hue(s));
            dc.DrawRectangle(new LinearGradientBrush(Hue(twilight?"#493F8C":"#03668B"),
                Hue(twilight?"#FFAC7C":"#DEFAEC"),78),null,new Rect(0,0,160,160));
            dc.DrawEllipse(Tone("#FFE4B5"),null,new Point(twilight?105:54,61),24,24);
            dc.DrawGeometry(Tone(twilight?"#CB667C":"#187996"),null,
                Geometry.Parse("M0 109 L42 76 56 88 75 69 104 96 137 77 160 89 160 160 0 160 Z"));
            dc.DrawGeometry(Tone(twilight?"#824975":"#0A546A"),null,
                Geometry.Parse("M0 82 L58 117 80 98 109 119 160 77 160 160 0 160 Z"));
            dc.DrawGeometry(Tone(twilight?"#3B264E":"#062E44"),null,
                Geometry.Parse("M0 110 L74 136 115 107 160 131 160 160 0 160 Z"));
        }
        var art=new RenderTargetBitmap(160,160,96,96,PixelFormats.Pbgra32);
        art.Render(visual);art.Freeze();return art;
    }
    static async Task MotionReel(Window win,Assembly assembly){
        await Task.Delay(200);
        var prefs=Get(win,"prefs");
        object New(string type,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+type)!,values)!;
        void Pref(string name,object value)=>prefs.GetType().GetProperty(name)!.SetValue(prefs,value);
        void Put(string name,object? value)=>win.GetType().GetField(name,Access)!.SetValue(win,value);
        void Draw(bool moving=true){Call(win,"Draw",moving,false);win.UpdateLayout();}
        void Peek(){Put("peek",true);Draw();}
        void Open(string view)=>Call(win,"Open",Enum.Parse(assembly.GetType("Island.View")!,view));
        void Close()=>Call(win,"Collapse");
        void Wheel(int delta)=>Call(win,"SwitchHoverView",delta,new Point(win.ActualWidth/2,28));
        object WeatherCity()=>((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        var city=WeatherCity();
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,61,18,true));
        Pref("Floating",true);
        Pref("Launch",new List<string>{Path.Combine(Environment.SystemDirectory,"notepad.exe"),Path.Combine(Environment.SystemDirectory,"calc.exe"),
            Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows),"explorer.exe"),Path.Combine(Environment.SystemDirectory,"charmap.exe")});
        Call(win,"InstallHourlyFixture");
        var art1=CoverScene(false);var art2=CoverScene(true);
        object Track(bool second=false,bool playing=true){
            var track=New("MediaInfo",second?"暮色航线":"远山来信",second?"日落之后":"岛屿电台",playing,
                TimeSpan.FromSeconds(second?5:93),TimeSpan.FromSeconds(228),true,true,true,second?art2:art1);
            track.GetType().GetProperty("CanSeek")!.SetValue(track,true);
            return track;
        }
        object Work(string status="正在执行",int quota=86){
            var state=New("CodexState",true,"5 小时剩余 "+quota+"%","5 小时剩余 "+quota+"% · 18:00 重置",status,new[]{"整理装配图与明细表"},true);
            state.GetType().GetProperty("WeekQuota",Access)!.SetValue(state,"本周剩余 72%");
            return state;
        }
        object Group(int count,bool active)=>New("CaptureGroup",count,0,0,active);
        void Privacy(bool mic,bool cam,bool location=false){
            var status=New("PrivacyState",Group(4,mic),Group(2,cam));
            status.GetType().GetProperty("LocationActive",Access)!.SetValue(status,location);
            Call(win,"SetPrivacy",status,true);
        }
        win.Resources.MergedDictionaries.Clear();
        win.Resources.MergedDictionaries.Add(new ResourceDictionary{Source=new Uri("/Island;component/Theme.xaml",UriKind.Relative)});
        Put("agent",Work());Put("media",Track());Put("mediaAt",Environment.TickCount64);
        Close();Draw(false);Privacy(false,false);
        const int width=616;
        async Task Clip(string id,int height,params (int Time,Action Fire)[] steps){
            win.UpdateLayout();
            var visual=new DrawingVisual();
            using(var dc=visual.RenderOpen()){
                var read=new Rect((win.ActualWidth-width)*.5+(id=="liquid"?48:0),0,width,height);
                dc.DrawRectangle(new VisualBrush((Visual)win.Content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=read,
                    Stretch=Stretch.Fill},null,new Rect(0,0,width,height));
            }
            BitmapSource Shot(){
                var bitmap=new RenderTargetBitmap(width*5/4,height*5/4,120,120,PixelFormats.Pbgra32);
                bitmap.Render(visual);bitmap.Freeze();return bitmap;
            }
            await Task.Delay(350);_=Shot();
            var folder=Directory.CreateDirectory(Path.Combine(root,id)).FullName;
            var samples=new List<(int Stamp,BitmapSource Frame)>();
            int cursor=0,total=steps[^1].Time;
            double maxHeight=0;
            var clock=Stopwatch.StartNew();
            while(clock.ElapsedMilliseconds<total){
                int now=(int)clock.ElapsedMilliseconds;
                while(cursor<steps.Length-1&&steps[cursor].Time<=now){
                    steps[cursor++].Fire();win.UpdateLayout();
                    Log($"EVENT {id} {cursor} at={now}");
                }
                int age=cursor==0?1000:now-steps[cursor-1].Time;
                int period=id=="signal"?32:age<400?16:47;
                if(samples.Count==0||now-samples[^1].Stamp>=period){
                    samples.Add((now,Shot()));
                    var box=((FrameworkElement)Get(win,"frame")).Clip?.Bounds??Rect.Empty;
                    if(!box.IsEmpty)maxHeight=Math.Max(maxHeight,box.Bottom);
                }
                await Task.Delay(2);
            }
            Yes(cursor==steps.Length-1&&samples.Count>total/67&&maxHeight>20&&maxHeight<height-2,
                $"Reel {id} spans all cues. Frames={samples.Count} maxBottom={maxHeight:F2} height={height}");
            for(int i=0;i<samples.Count;i++){
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(samples[i].Frame));
                using var f=File.Create(Path.Combine(folder,$"frame-{i:0000}.png"));enc.Save(f);
            }
            File.WriteAllLines(Path.Combine(folder,"times.txt"),samples.Select(p=>p.Stamp.ToString()).Append(total.ToString()));
            samples.Clear();
        }
        await Clip("open",508,(205,Peek),(822,()=>Open("Home")),(1424,()=>Call(win,"SetHourlyHover",true)),
            (2220,()=>Call(win,"SetHourlyHover",false)),(2670,Close),(3320,()=>{}));
        await Clip("liquid",296,(190,()=>Privacy(true,false)),(734,()=>Privacy(true,true,true)),(1410,Peek),
            (2180,Close),(2740,()=>Privacy(false,false)),(3310,()=>{}));
        Peek();Draw(false);
        await Clip("music",320,(218,()=>Wheel(-120)),(920,()=>Call(win,"Music",Track(true))),
            (1490,()=>Call(win,"Music",Track(true,false))),(2070,()=>Call(win,"Music",Track(true))),
            (2610,()=>Wheel(120)),(3300,()=>Wheel(-120)),(3920,()=>{}));
        Close();Draw(false);Open("Home");Draw(false);
        await Clip("tabs",564,(210,()=>Open("Shelf")),(925,()=>Open("Tools")),(1435,()=>Open("Shelf")),
            (1560,()=>Open("Home")),(2310,()=>{}));
        Close();Pref("Floating",false);Draw(false);
        await Clip("reverse",460,(220,Peek),(344,Close),(488,Peek),(972,()=>Open("Home")),
            (1104,Close),(1610,Peek),(2150,Close),(2770,()=>{}));
        Pref("Floating",true);Put("media",null);Put("agent",Work("正在执行",90));Draw(false);
        await Clip("signal",240,(240,()=>Call(win,"Agent",Work())),(931,()=>Call(win,"ApplyCodex",Work("等待你操作"))),
            (2020,()=>Call(win,"ApplyCodex",Work())),(2700,()=>Call(win,"Notify","Codex 任务完成","",4)),(7220,()=>{}));
        var logic=Get(win,"logic");
        Call(logic,"Clear");
        Put("agent",New("CodexState",true,"本周剩余 76%","","暂无任务",Array.Empty<string>(),true));
        Pref("StretchEnabled",true);Pref("WaterEnabled",true);
        var both=Enum.ToObject(assembly.GetType("Island.BreakType")!,3);
        void Intervals(int stand,int drink){
            Pref("StretchMinutes",stand);Pref("WaterMinutes",drink);
            Call(Get(win,"breaks"),"Reset",prefs,both,0L);
            Draw();
        }
        void Alert(){
            Call(logic,"Remind",both,Environment.TickCount64);
            Call(win,"ShowNotices");
        }
        void ResetEvents(){Call(logic,"Clear");Call(win,"ShowNotices");}
        Intervals(45,30);Close();Draw(false);
        await Clip("habit",432,(224,Alert),(1051,ResetEvents),(1500,()=>Open("Wellness")),
            (2060,()=>Intervals(50,35)),(2420,()=>Intervals(55,30)),(2800,Close),(3320,()=>{}));
        var files=(List<string>)Get(win,"shelf").GetType().GetProperty("Files",Access)!.GetValue(Get(win,"shelf"))!;
        var folder=Directory.CreateDirectory(Path.Combine(root,"samples")).FullName;
        var sampleNames=new[]{"轴承座装配图","零件明细表","检验记录","装配说明","螺孔位置","复核清单"}
            .Select(f=>Path.Combine(folder,f+".txt")).ToArray();
        foreach(var name in sampleNames)if(!File.Exists(name))using(File.Open(name,FileMode.CreateNew)){}
        void Receive(){Put("receivingDrop",true);Open("Shelf");}
        void Land(){
            files.AddRange(sampleNames);Put("receivingDrop",false);Draw();
            Call(win,"FlyToShelf",new Point(win.ActualWidth*.5+138,69));
        }
        files.Clear();Close();Draw(false);
        await Clip("parcel",452,(213,Receive),(980,Land),(1995,()=>Open("Home")),(2620,Close),(3100,()=>{}));
        files.Clear();
    }
}
