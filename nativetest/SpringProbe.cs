using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

// Off-screen WPF samples only. The desktop is never captured.
static partial class Integration
{
    static async Task SpringProbe(Window win,Assembly assembly){
        var prefs=Get(win,"prefs");
        object New(string type,params object?[] values)=>Activator.CreateInstance(assembly.GetType("Island."+type)!,values)!;
        void Set(string name,object value)=>prefs.GetType().GetProperty(name)!.SetValue(prefs,value);
        void Put(string name,object value)=>win.GetType().GetField(name,Access)!.SetValue(win,value);
        double Height(string name="currentOutline"){
            object v=Get(win,name);
            return (double)v.GetType().GetProperty("Height")!.GetValue(v)!;
        }
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Set("Place",city);Set("Cached",New("Reading",city,DateTimeOffset.Now,2,18,true));
        Call(win,"InstallHourlyFixture");
        var state=New("CodexState",true,"5 小时剩余 86%","5 小时剩余 86% · 18:00 重置","正在执行",new[]{"整理装配图纸与明细表"},true);
        state.GetType().GetProperty("WeekQuota",Access)!.SetValue(state,"本周剩余 72%");
        Put("agent",state);
        Put("media",New("MediaInfo","远山来信","示例歌手",true,TimeSpan.FromSeconds(93),TimeSpan.FromSeconds(228),true,true,true,null));
        var home=Enum.Parse(assembly.GetType("Island.View")!,"Home");
        void Preview(){Put("peek",true);Call(win,"Draw",true,false);}
        const int w=448,h=522;
        var view=new Rect((win.ActualWidth-w)/2,0,w,h);
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen()){
            var brush=new VisualBrush((Visual)win.Content){ViewboxUnits=BrushMappingMode.Absolute,Viewbox=view,Stretch=Stretch.Fill};
            dc.DrawRectangle(brush,null,new Rect(0,0,w,h));
        }
        RenderTargetBitmap Shot(){
            var b=new RenderTargetBitmap(w*3/2,h*3/2,144,144,PixelFormats.Pbgra32);
            b.Render(visual);b.Freeze();return b;
        }
        foreach(var floating in new[]{true,false}){
            Set("Floating",floating);Call(win,"Collapse");Call(win,"Draw",false,false);win.UpdateLayout();
            await Task.Delay(180);_=Shot();
            string name=floating?"spring-capsule":"spring-waterfall";
            var dir=Directory.CreateDirectory(Path.Combine(root,name)).FullName;
            var delays=new List<int>();
            var frames=new List<BitmapSource>();
            void Hold(int ms){frames.Add(Shot());delays.Add(ms);}
            async Task Animate(string stage,Action action,int hold){
                double initial=Height();
                action();win.UpdateLayout();
                double target=Height("end");
                var sw=Stopwatch.StartNew();
                var heights=new List<double>();
                int prev=0;
                while(sw.ElapsedMilliseconds<415){
                    int stamp=(int)sw.ElapsedMilliseconds;
                    if(stamp-prev>=10){
                        if(prev!=0)delays[^1]=stamp-prev;
                        prev=stamp;
                        heights.Add(Height());
                        Hold(17);
                    }
                    await Task.Delay(2);
                }
                delays[^1]=hold;
                double beyond=target>initial?heights.Max()-target:target-heights.Min();
                Log($"{name} {stage} h={initial:f1}->{target:f1} excursion={beyond:f2} frames={heights.Count}");
                Yes(Math.Abs(Height()-target)<.01&&target+16<h&&heights.Count>=10,stage+" reaches exact position");
                Yes(beyond>.06&&beyond<8.1,stage+" measured smooth rebound");
            }
            Hold(530);
            await Animate("preview",Preview,590);
            Yes(!(bool)Get(win,"hourlyOpen"),"preview only shows current weather");
            await Animate("expand",()=>Call(win,"Open",home),510);
            await Animate("weather",()=>Call(win,"SetHourlyHover",true),990);
            await Animate("leave",()=>Call(win,"SetHourlyHover",false),380);
            await Animate("close",()=>Call(win,"Collapse"),420);
            for(int n=0;n<frames.Count;n++){
                var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(frames[n]));
                using var file=File.Create(Path.Combine(dir,$"frame-{n:0000}.png"));enc.Save(file);
            }
            File.WriteAllLines(Path.Combine(dir,"delays.txt"),delays.Select(v=>v.ToString()));
            frames.Clear();
        }
    }
}
