using System;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Collections.Generic;

static partial class Integration
{
    static object WaterMask(Assembly a,int mask,int off=0){
        object New(string name,params object[] items)=>Activator.CreateInstance(a.GetType("Island."+name,true)!,items)!;
        object Input(int count,int bit)=>New("CaptureGroup",count,(off&bit)!=0?count:0,0,(mask&bit)!=0);
        var v=New("PrivacyState",Input(4,1),Input(2,2));
        v.GetType().GetProperty("LocationActive",Access)!.SetValue(v,(mask&4)!=0);
        return v;
    }

    // No controller, input or device. Check the drawing at command time,
    // during handover to a new animation, and after the last frame.
    static async Task LiquidProbe(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        bool moving=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        if(!moving)return;
        int attempts=0,flash=0,flat=0,uncleared=0,displaced=0,invalid=0;
        foreach(bool pill in new[]{true,false}){
            stage("peek",pill,true);
            var views=CurrentWindows(main).Select(n=>(DependencyObject)Get(n,"water")).ToArray();
            DependencyProperty? Key(string field)=>(DependencyProperty?)views[0].GetType().GetField(field,BindingFlags.Static|BindingFlags.NonPublic)?.GetValue(null);
            double Spin(DependencyObject w)=>w.GetType().GetField("waitingTurn",Access)?.GetValue(w) is RotateTransform turn?turn.Angle:0;
            void Show(int mask,int blocked,bool busy,bool animate){
                var state=WaterMask(a,mask,blocked);
                foreach(var w in views)Call(w,"Show",state,true,false,busy,busy,animate);
            }
            void Sample(string[] fields,Action action){
                var keys=fields.Select(f=>Key(f)!).ToArray();
                double[] Values()=>views.SelectMany(w=>keys.Select(k=>(double)w.GetValue(k))).ToArray();
                var before=Values();
                action();
                foreach(var delta in before.Zip(Values(),(x,y)=>Math.Abs(x-y))){
                    attempts++;if(delta>.001)flash++;
                }
            }
            Show(4,0,false,false);
            var first=views.Select(w=>(Region(w,"Near"),Region(w,"Far"),Region(w,"Third"))).ToArray();
            foreach(int tone in new[]{1,-1,1,0,1,-1,0}){
                Sample(["MicHover","CamHover"],()=>{
                    foreach(var w in views)foreach(bool camera in new[]{true,false})
                        Call(w,"Feedback",camera,(double)tone,tone<0?74:145);
                });
                await RenderTurn(main,tone==-1?24:53);
            }
            foreach(var pair in new[]{(7,3),(4,0),(5,1),(6,2),(7,0),(4,3),(7,0)}){
                Sample(["MicUse","CamUse","MicBlock","CamBlock"],()=>Show(pair.Item1,pair.Item2,false,true));
                await RenderTurn(main,43);
            }
            Show(7,0,false,false);
            Show(7,0,true,true);
            var phases=new HashSet<int>();
            for(int i=0;i<7;i++){
                await RenderTurn(main,34);
                for(int j=0;j<views.Length;j++){
                    var w=views[j];
                    phases.Add((int)(Spin(w)*10));
                    if(Region(w,"Near")!=first[j].Item1||Region(w,"Far")!=first[j].Item2||Region(w,"Third")!=first[j].Item3)displaced++;
                    if(((Button)Get(w,"mic")).IsEnabled||((Button)Get(w,"cam")).IsEnabled)invalid++;
                }
            }
            if(phases.Count<3)flat++;
            Show(7,0,false,true);await RenderTurn(main,290);
            foreach(var w in views){
                if((bool)Get(w,"queued")||Spin(w)!=0||new[]{"MicHover","CamHover","MicBlock","CamBlock"}.Any(k=>(double)w.GetValue(Key(k)!)!=0))uncleared++;
            }
            Show(7,3,true,true);await RenderTurn(main,74);
            foreach(var w in views){
                if(Spin(w)!=0)invalid++;
            }
            Show(7,0,true,false);await RenderTurn(main,70);
            foreach(var w in views){
                if(Spin(w)!=0)invalid++;
                Call(w,"Show",WaterMask(a,0),false,true,false,false,false);
            }
            Log($"WATER pill={pill} phases={phases.Count} invalid={invalid} displaced={displaced} uncleared={uncleared}");
        }
        Log($"INK attempts={attempts} flash={flash} noResponse={flat}");
        Yes(flash==0&&attempts>0,"continuous hover, press, occupied and blocked tint on immediate retarget");
        Yes(displaced+invalid+flat+uncleared==0,"busy arc animates in place; disabled, static and settled frames release the clock");
    }

    static Task LiquidTransit(Window main,Assembly a,Action<string,bool,bool> stage,Action<Window,string,object?> set){
        int frames=0,overlap=0,unbacked=0,jump=0,overflow=0,late=0;
        string error="";
        var states=Enumerable.Range(0,8).Select(v=>WaterMask(a,v)).ToArray();
        foreach(bool pill in new[]{true,false}){
            stage("calm",pill,true);
            foreach(var n in CurrentWindows(main)){
                var w=Get(n,"water");
                Rect R(string name)=>Region(w,name);
                void Show(int i,bool animate){
                    bool peek=i>=8;
                    Call(w,"Show",states[peek?(i==8?0:7):i],peek,!peek,false,false,animate);
                    Call(w,"PaintNow");
                }
                var mic=(Button)Get(w,"mic");var cam=(Button)Get(w,"cam");
                void Probe(double u,int to,string key){
                    frames++;Call(w,"MoveTo",u);Call(w,"PaintNow");
                    var parts=new[]{R("Near"),R("Far"),R("Third")};
                    var icons=new[]{R("MicIcon"),R("CamIcon"),R("LocationIcon")}.Where(v=>!v.IsEmpty&&v.Width>=4.5).ToArray();
                    bool Inside(Point p,Rect b){
                        if(b.IsEmpty)return false;
                        double r=b.Height*.5,x=Math.Clamp(p.X,b.Left+r,Math.Max(b.Left+r,b.Right-r));
                        return (p-new Point(x,b.Top+r)).Length<=r+.12;
                    }
                    if(parts.Any(p=>!p.IsEmpty&&(!double.IsFinite(p.Height+p.Width+p.X+p.Y)||p.Right>=n.ActualWidth||p.Top<0)))overflow++;
                    for(int i=0;i<icons.Length;i++){
                        var icon=icons[i];
                        var l=Middle(icon)+new Vector(-.49*icon.Width,.34*icon.Height);
                        var r=Middle(icon)+new Vector(.49*icon.Width,.34*icon.Height);
                        if(!parts.Any(p=>Inside(l,p))||!parts.Any(p=>Inside(r,p)))unbacked++;
                        if(i>0&&icon.Left<icons[i-1].Right-.01)overlap++;
                    }
                    if(to<8&&(mic.IsHitTestVisible||cam.IsHitTestVisible))late++;
                    if(error==""&&overlap+unbacked+jump+overflow+late>0)
                        error=$"{key} f={u:F3} live={string.Join(",",((double[])Get(w,"live")).Select(v=>v.ToString("F3")))} {string.Join("/",parts.Concat(icons))}";
                }
                void Start(int to){
                    var before=(double[])((double[])Get(w,"live")).Clone();
                    Show(to,true);
                    if(!before.Zip((double[])Get(w,"live"),(x,y)=>Math.Abs(x-y)).All(d=>d<.0001))jump++;
                }
                for(int start=0;start<10;start++)for(int to=0;to<10;to++){
                    if(start==to)continue;
                    Show(start,false);Start(to);
                    for(int i=0;i<=80;i++)Probe(i/80d,to,$"{start}>{to}");
                }
                var seed=new Random(1337);
                Show(7,false);int last=7;
                for(int change=0;change<480;change++){
                    int to=seed.Next(10);
                    if(to==last)to=(to+1)%10;
                    Start(to);
                    for(int i=0,stop=seed.Next(1,24);i<=stop;i++)Probe(i/35d,to,$"burst{change} {last}>{to}");
                    last=to;
                }
                Show(0,false);
            }
            Log($"LIQUID pill={pill} frames={frames} overlap={overlap} unbacked={unbacked} jump={jump} overflow={overflow} late={late} {error}");
        }
        Yes(frames>0&&overlap+unbacked+jump+overflow+late==0,"all 90 direct changes and 480 interruptions per display and shape preserve the glyphs and hit areas");
        return Task.CompletedTask;
    }
}
