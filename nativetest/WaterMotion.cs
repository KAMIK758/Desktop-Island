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

static partial class Integration
{
    // Render only the WPF visual tree using fixtures, never the live desktop.
    static async Task WaterMotion(Window n,Assembly assembly){
        var prefs=Get(n,"prefs");
        object New(string name,params object[] args)=>Activator.CreateInstance(assembly.GetType("Island."+name)!,args)!;
        void Pref(string name,object v)=>prefs.GetType().GetProperty(name)!.SetValue(prefs,v);
        void Put(string key,object value)=>n.GetType().GetField(key,Access)!.SetValue(n,value);
        var city=((Array)assembly.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,2,-6,true));
        Put("agent",New("CodexState",true,"本周剩余 84%","","暂无任务",Array.Empty<string>(),true));
        void State(bool mic,bool cam,bool blocked=false,bool animate=true,bool locate=false){
            object Group(int count,bool active)=>New("CaptureGroup",count,blocked?count:0,0,active);
            var state=New("PrivacyState",Group(4,mic),Group(2,cam));
            state.GetType().GetProperty("LocationActive",Access)!.SetValue(state,locate);
            Call(n,"SetPrivacy",state,animate);
        }
        void Peek(bool hover){Put("peek",hover);Call(n,"Draw",true,false);}
        const int w=578,h=142;
        var brush=new VisualBrush((Visual)n.Content){
            ViewboxUnits=BrushMappingMode.Absolute,Viewbox=new Rect(n.ActualWidth/2-224,0,w,h),Stretch=Stretch.Fill};
        var visual=new DrawingVisual();
        using(var dc=visual.RenderOpen())dc.DrawRectangle(brush,null,new Rect(0,0,w,h));
        foreach(bool capsule in new[]{true,false}){
            Pref("Floating",capsule);Put("peek",false);
            Call(n,"Draw",false,false);State(false,false,false,false);n.UpdateLayout();await Task.Delay(175);
            var dir=Directory.CreateDirectory(Path.Combine(root,capsule?"drop-capsule":"drop-waterfall")).FullName;
            var frames=new List<BitmapSource>();var delays=new List<int>();
            void Shot(int duration){
                var bitmap=new RenderTargetBitmap(2*w,2*h,192,192,PixelFormats.Pbgra32);
                bitmap.Render(visual);bitmap.Freeze();frames.Add(bitmap);delays.Add(duration);
            }
            async Task Motion(Action run,int ms,int hold){
                run();n.UpdateLayout();
                var sw=Stopwatch.StartNew();
                int prev=0;
                while(sw.ElapsedMilliseconds<ms){
                    await Task.Delay(6);
                    int stamp=(int)sw.ElapsedMilliseconds;
                    if(stamp-prev<12)continue;
                    if(prev!=0)delays[^1]=stamp-prev;
                    prev=stamp;Shot(16);
                }
                await Task.Delay(34);Shot(hold);
            }
            Shot(410);
            await Motion(()=>State(false,false,locate:true),350,715);
            await Motion(()=>State(true,false,locate:true),283,480);
            await Motion(()=>State(true,true,locate:true),283,895);
            await Motion(()=>Peek(true),385,725);
            await Motion(()=>State(false,true),265,510);
            await Motion(()=>Peek(false),344,780);
            await Motion(()=>Peek(true),385,320);
            await Motion(()=>State(false,true,locate:true),270,490);
            await Motion(()=>Peek(false),344,710);
            await Motion(()=>State(false,false,locate:true),290,440);
            await Motion(()=>State(false,false),300,350);
            Yes(frames.Count>=110&&delays.Count(t=>t>=250)==12,"Complete water sequence "+frames.Count);
            for(int k=0;k<frames.Count;k++){
                var encoder=new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(frames[k]));
                using var f=File.Create(Path.Combine(dir,$"frame-{k:0000}.png"));
                encoder.Save(f);
            }
            File.WriteAllLines(Path.Combine(dir,"delays.txt"),delays.Select(v=>v.ToString()));
            frames.Clear();
        }
    }
}
