using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    // No coordinate API is used here, including the optional passive observation.
    static void CheckLocationSignals(Assembly a){
        var status=a.GetType("Island.LocationBadge");
        Yes(status!=null,"taskbar privacy marker source is present");
        var filter=status!.GetMethod("Matches",BindingFlags.Static|BindingFlags.NonPublic)!;
        bool Match(string label,string cls="SystemTray.AccentText",string id="SystemTrayIcon",bool hidden=false,string help="")=>
            (bool)filter.Invoke(null,[cls,id,hidden,label,help])!;
        Yes(Match("你的位置正在使用中")&&Match("正在使用定位")&&Match("位置"),"Windows location privacy icon");
        Yes(Match("Location in use")&&Match("Microphone & location in use","SystemTray.AccentButton"),"English and merged indicator");
        Yes(Match("系统隐私",help:"正在使用你的位置信息"),"tooltip-only system location marker");
        Yes(!Match("定位","SystemTray.NormalButton")&&!Match("location","Button"),"third-party tray apps cannot light the indicator");
        Yes(!Match("定位",id:"AppIcon")&&!Match("Location",hidden:true),"taskbar apps and hidden controls ignored");
        Yes(!Match("摄像头和麦克风正在使用")&&!Match("")&&!Match("请勿打扰"),"no location for unrelated indicators");
        var type=a.GetType("Island.LocationActivity");
        Yes(type!=null,"Location-only activity source installed");
        var method=type!.GetMethod("InUse",BindingFlags.Static|BindingFlags.NonPublic|BindingFlags.Public)!;
        const long now=133820320000000000L,boot=now-300_000_000_000L;
        bool On(long start,long stop)=> (bool)method.Invoke(null,[start,stop,boot,now])!;
        Yes(On(now-6000000,0),"recent start with an explicit open marker is in use");
        Yes(On(boot+100,0),"long running request is not aged out");
        Yes(!On(now-300000,now-200000),"completed use does not remain active");
        Yes(!On(now-300000,now-300000),"instantaneous closed pair is not active");
        Yes(!On(now-300000,-1)&&!On(0,0),"missing values are not evidence of activity");
        Yes(!On(boot-60000000,0)&&!On(now+600000000,0),"ignore pre-boot and future open records");
        Yes(!On(now-100000,now-200000),"a stale non-zero stop is not an open marker");
        var f=Activator.CreateInstance(a.GetType("Island.LocationPulse",true)!)!;
        bool Feed(long ms,bool active=false,long end=-1,bool reset=false,bool allowed=true)=>
            (bool)Call(f,"Update",allowed,active,end<0?0L:now+end*10000L,now+ms*10000L,ms,reset)!;
        Yes(!Feed(200,false,199,true),"startup does not replay location history");
        Yes(Feed(300,true),"activation is immediate");
        Yes(Feed(370,false,360),"very short uses stay readable");
        Yes(!Feed(1700,false,360),"no permanent idle arrow");
        Yes(!Feed(1800,false,360),"same record is not repeated");
        Yes(Feed(2100,false,2085),"start and stop coalesced in one change are visible");
        Yes(!Feed(3420,false,2085),"coalesced pulse ends");
        Yes(!Feed(4020,false,3920,true),"reconnect keeps old activity quiet");
        Yes(Feed(4450,true)&&Feed(55500,true)&&!Feed(55580,false,55560),"sustained use ends without renewed afterglow");
        Yes(Feed(56000,true)&&!Feed(56050,false,56025,false,false),"permission disabled clears the pulse");
        Yes(!Feed(56200,false,56025),"permission restore alone does not show a location icon");
        Yes(!Feed(123000,false,56250),"outdated updates cannot wake a new status");
        Yes(Feed(123050,true,-1,true),"reconnect restores current use");
        Yes(Feed(125000,true,124920),"a different client finishing does not hide an active client");
        Yes(!Feed(125100,false,125080),"last client closes the marker");
    }

    static async Task LocationProbe(Window main,Assembly a,string mode){
        if(mode=="--location-signal"){CheckLocationSignals(a);return;}
        await Task.Delay(320);
        var peers=((IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        var prefs=Get(main,"prefs");
        void Pref(string key,object value)=>prefs.GetType().GetProperty(key,Access)!.SetValue(prefs,value);
        void Set(object target,string field,object value)=>target.GetType().GetField(field,Access)!.SetValue(target,value);
        object New(string name,params object[] values)=>Activator.CreateInstance(a.GetType("Island."+name,true)!,values)!;
        object Id(string type,string name)=>Enum.Parse(a.GetType("Island."+type,true)!,name);
        object Group(int num,bool used)=>New("CaptureGroup",num,0,0,used);
        var city=((Array)a.GetType("Island.WeatherService")!.GetField("Popular")!.GetValue(null)!).GetValue(0)!;
        Pref("Place",city);Pref("Cached",New("Reading",city,DateTimeOffset.Now,2,-6,true));Pref("Floating",true);
        var idle=New("CodexState",true,"本周剩余 61%","","暂无任务",Array.Empty<string>(),true);
        foreach(var n in peers){
            Call(n,"Collapse");Call(n,"Agent",idle);Call(n,"Draw",false,false);n.UpdateLayout();
        }
        var property=a.GetType("Island.PrivacyState")!.GetProperty("LocationActive",Access);
        Yes(property!=null,"a live location field exists on the shared sensor snapshot");
        if(mode=="--location-observe"){
            Call(main,"StartPrivacy");
            var clock=Stopwatch.StartNew();
            bool seen=false,ended=false;
            var source=Get(Get(main,"captureMonitor"),"location");
            var badge=Get(Get(main,"captureMonitor"),"badge");
            bool? wasOn=null;
            bool rendered=false;
            long previous=0;
            bool? last=null;
            try{
                while(clock.ElapsedMilliseconds<24000){
                    long scan=(long)Get(source,"notBefore");
                    if(scan!=previous){
                        previous=scan;
                        Log($"SCAN at={clock.ElapsedMilliseconds} ready={Get(source,"root")!=null} armed={Get(source,"armed")}");
                    }
                    bool on=(bool)Member(badge,"Active");
                    if(wasOn!=on){
                        Log($"BADGE at={clock.ElapsedMilliseconds} active={on}");wasOn=on;
                    }
                    bool live=(bool)property!.GetValue(Get(main,"privacy"))!;
                    int shown=peers.Count(x=>Region(Get(x,"water"),"LocationIcon").Width>7);
                    if(last!=live){
                        Log($"SENSOR at={clock.ElapsedMilliseconds} live={live}");
                        last=live;
                    }
                    if(clock.ElapsedMilliseconds>1300&&(long)Get(badge,"expires")>=0&&!File.Exists("observer.ready")){
                        if(live){Log("PREEXISTING");return;}
                        if(peers.Length==0){Log("No displays");return;}
                        File.WriteAllText("observer.ready","READY");Log("READY");
                    }
                    if(live&&shown==peers.Length&&!seen){
                        Log($"SHOWN at={clock.ElapsedMilliseconds} displays={shown}");seen=true;
                    }
                    if(live&&seen&&!rendered&&peers.All(x=>Region(Get(x,"water"),"LocationIcon").Width>=15)){
                        for(int k=0;k<peers.Length;k++)DropImage(peers[k],"indicator-"+k);
                        rendered=true;
                        Log($"WPF at={clock.ElapsedMilliseconds} displays={peers.Length}");
                    }
                    if(seen&&!live&&shown==0&&peers.All(x=>Region(Get(x,"water"),"LocationIcon").IsEmpty)){
                        Log($"HIDDEN at={clock.ElapsedMilliseconds}");ended=true;break;
                    }
                    await Task.Delay(16);
                }
            }finally{ ((IDisposable)Get(main,"captureMonitor")).Dispose(); }
            Yes(seen&&rendered&&ended,"location received, rendered on all monitors and released");
            return;
        }
        void Send(int bits,bool motion){
            var state=New("PrivacyState",Group(4,(bits&1)!=0),Group(2,(bits&2)!=0));
            property!.SetValue(state,(bits&4)!=0);
            Call(main,"SetPrivacy",state,motion);
        }
        if(mode=="--water-return"){WaterReturn(peers,Send);return;}
        if(mode=="--location-replay"){await LocationReplay(a,peers,Send);return;}
        Yes(peers.Length==System.Windows.Forms.Screen.AllScreens.Length,"fixture covers all attached displays");
        foreach(var n in peers){
            var w=Get(n,"water");
            var mic=(Button)Get(w,"mic");var cam=(Button)Get(w,"cam");
            var frame=(Grid)Get(n,"frame");
            int dpi=(int)VisualTreeHelper.GetDpi(n).PixelsPerInchX;
            Rect Near()=>Region(w,"Near");Rect Far()=>Region(w,"Far");Rect Third()=>Region(w,"Third");
            Rect[] Icons()=>[Region(w,"MicIcon"),Region(w,"CamIcon"),Region(w,"LocationIcon")];
            bool Hit(Point point)=>(bool)Call(n,"OverInteractiveArea",point)!;
            bool ButtonAt(Point point,Button b)=>n.InputHitTest(point) is DependencyObject o&&(o==b||b.IsAncestorOf(o));
            void Draw(bool motion){Call(n,"Draw",motion,false);n.UpdateLayout();}
            void Peek(bool on,bool motion){Set(n,"peek",on);Draw(motion);}
            foreach(bool floating in new[]{true,false}){
                string tag=(floating?"capsule-":"waterfall-")+dpi;
                Pref("Floating",floating);Set(n,"desktop",Id("Desktop","Normal"));Call(n,"Collapse");Peek(false,false);
                Send(0,false);var bare=frame.Clip.Bounds;
                Send(1,false);var single=Near();
                foreach(int bits in new[]{0,4,1,2,3,5,6,7}){
                    Send(bits,false);n.UpdateLayout();
                    int number=(bits&1)+((bits>>1)&1)+((bits>>2)&1);
                    var icons=Icons();var active=icons.Where(i=>!i.IsEmpty).ToArray();
                    string id=tag+" mask="+bits;
                    Yes(Enumerable.Range(0,3).All(i=>!icons[i].IsEmpty==((bits&(1<<i))!=0)),id+" exact occupied icons");
                    Yes(Far().IsEmpty&&Third().IsEmpty&&frame.Clip.Bounds==bare,id+" one compact background and unchanged island");
                    if(number==0){Yes(Near().IsEmpty&&!Hit(Middle(single)),id+" no idle hotspot");continue;}
                    var drop=Near();
                    Yes(drop.Left==single.Left&&drop.Top==single.Top&&drop.Height==single.Height&&
                        drop.Width==single.Width+(number-1)*22&&drop.Right<n.ActualWidth,id+" right-only extension");
                    Yes(active.All(i=>drop.Contains(i)&&Math.Abs(Middle(i).Y-Middle(drop).Y)<.01&&i.Width>=15&&Hit(Middle(i)))&&
                        active.Zip(active.Skip(1),(a,b)=>b.Left-a.Right).All(g=>g>4),id+" aligned with optical gaps and live hover");
                    Yes(!mic.IsHitTestVisible&&!cam.IsHitTestVisible&&!Hit(new Point(drop.Right+3,Middle(drop).Y)),id+" compact marker never toggles devices");
                    if((bits&4)!=0)DropImage(n,id.Replace(" mask=","-loc-"));
                }
                Peek(true,false);var loc=Third();var icon=Icons()[2];
                Log($"LAYOUT {tag} shell={frame.Clip.Bounds} water={Near()} camera={Far()} third={loc} icon={icon} width={n.ActualWidth} mode={Get(w,"mode")}");
                DropImage(n,tag+"-loc-preview");
                Yes(!loc.IsEmpty&&loc.Contains(icon)&&loc.Left>Far().Right+3&&loc.Right+1<n.ActualWidth,tag+" preview shows separate location status within gutter");
                Yes(ButtonAt(Middle(Near()),mic)&&ButtonAt(Middle(Far()),cam)&&!ButtonAt(Middle(icon),mic)&&!ButtonAt(Middle(icon),cam)&&Hit(Middle(icon)),tag+" indicator is passive, microphone and camera still work");
                Yes(Enumerable.Range((int)frame.Clip.Bounds.Right-6,(int)(Middle(loc).X-frame.Clip.Bounds.Right)+6)
                    .All(x=>Hit(new Point(x,Middle(loc).Y))),tag+" pointer corridor reaches location");
                Yes(!Hit(new Point(loc.Right+2,Middle(loc).Y))&&!Hit(new Point(loc.Right-1,loc.Bottom-1)),tag+" no rectangular hit beyond last circle");
                Yes(Nodes((DependencyObject)w).OfType<Button>().Count()==2&&Nodes((DependencyObject)w).OfType<FrameworkElement>().All(e=>e.ToolTip==null),tag+" no location toggle or hover text");
                var prevMic=Near();var prevCam=Far();
                Send(3,false);n.UpdateLayout();
                Yes(Third().IsEmpty&&Near()==prevMic&&Far()==prevCam&&!Hit(Middle(loc)),tag+" inactive location does not move the preview controls");
                Send(4,false);n.UpdateLayout();
                Yes(Third()==loc&&ButtonAt(Middle(prevCam),cam)&&!Icons()[2].IsEmpty,tag+" location on its own also survives preview");
                Call(n,"Open",Id("View","Home"));Draw(false);
                Yes(Near().IsEmpty&&Third().IsEmpty&&Icons().All(i=>i.IsEmpty),tag+" expanded panel suppresses all satellite art");
                Call(n,"Collapse");
                foreach(string state in new[]{"Full","Moving"}){
                    Set(n,"desktop",Id("Desktop",state));Draw(false);
                    Yes(Near().IsEmpty&&Third().IsEmpty&&!Hit(Middle(loc)),tag+" no detached glyph during "+state);
                }
                Set(n,"desktop",Id("Desktop","Normal"));Send(7,false);Peek(false,false);
                Yes(Icons().All(i=>!i.IsEmpty),tag+" ordinary state resynchronizes");
                Send(0,false);
                if(!SystemParameters.ClientAreaAnimation||SystemParameters.HighContrast)continue;
                // A disk that is still inside the original capsule must not
                // overwrite its hairline rim with a black flash at the split.
                foreach(int m in new[]{4,3,5,7}){
                    Peek(false,false);Send(m,false);
                    var box=Near();var layer=(DrawingGroup)Get(Get(w,"art"),"Layer");
                    byte[] Still(){
                        var vis=new DrawingVisual();
                        using(var ctx=vis.RenderOpen()){
                            ctx.PushTransform(new TranslateTransform(3-box.Left,3-box.Top));ctx.DrawDrawing(layer);ctx.Pop();
                        }
                        var bmp=new RenderTargetBitmap(168,76,192,192,PixelFormats.Pbgra32);bmp.Render(vis);
                        var bytes=new byte[168*76*4];bmp.CopyPixels(bytes,168*4,0);return bytes;
                    }
                    var before=Still();Peek(true,true);Call(w,"MoveTo",.011d);Call(w,"PaintNow");
                    // Ignore the moving symbols. Compare only a three-DIP
                    // perimeter band at the original edges in premultiplied RGBA.
                    var after=Still();int changed=0,channels=0;
                    for(int i=0;i<before.Length;i+=4){
                        double x=(i/4%168+.5)/2-3,y=(i/4/168+.5)/2-3;
                        double dx=x-Math.Clamp(x,16,box.Width-16),dy=y-16;
                        double rr=dx*dx+dy*dy;
                        if(rr<14*14||rr>17*17)continue;
                        for(int j=i;j<i+4;j++)changed+=Math.Abs(before[j]-after[j]);
                        channels+=4;
                    }
                    Log($"RIM {tag} mask={m} delta={changed} mean={(double)changed/channels:F3}");
                    Yes(channels>3000&&changed<15000,tag+" stable initial outline "+m);
                    Peek(false,false);Send(0,false);
                }
                Send(7,false);
                var leave=(Border)Get(n,"outgoing");var enter=(FrameworkElement)Get(n,"page");
                foreach(bool hover in new[]{true,false}){
                    double lowest=1,overlap=0;TimeSpan? firstMixed=null;
                    bool observed=false,paired=false;
                    int simultaneous=0;
                    var links=(IList)Get(n,"songLinks");
                    void Inspect(object? source,EventArgs args){
                        if(args is not RenderingEventArgs e||leave.Child==null||leave.Visibility!=Visibility.Visible)return;
                        observed=true;
                        lowest=Math.Min(lowest,leave.Opacity+enter.Opacity);
                        // A shared icon and allowance travel on the same
                        // baseline. Measure the two *different* labels after
                        // their independent opacity, not the common layers.
                        double alpha=leave.Opacity,beta=enter.Opacity;
                        foreach(var link in links){
                            object Field(string key)=>link.GetType().GetProperty(key,Access)!.GetValue(link)!;
                            if(Field("Kind").ToString()!="Headline")continue;
                            if(!(bool)Field("Exchange"))throw new Exception("Expected an exchange of the greeting and idle headline");
                            paired=true;
                            alpha*=((Border)Field("Before")).Opacity;
                            beta*=((Border)Field("After")).Opacity;
                            if(Math.Min(alpha,beta)>.015)simultaneous++;
                            break;
                        }
                        if(Math.Min(alpha,beta)<.18)return;
                        firstMixed??=e.RenderingTime;
                        overlap=Math.Max(overlap,(e.RenderingTime-firstMixed.Value).TotalMilliseconds);
                    }
                    CompositionTarget.Rendering+=Inspect;
                    try{Peek(hover,true);await Task.Delay(420);}
                    finally{CompositionTarget.Rendering-=Inspect;}
                    Log($"INK {tag} open={hover} overlapMs={overlap:F1} floor={lowest:F3} linked={paired} collision={simultaneous}");
                    Yes(observed&&paired&&simultaneous==0&&lowest>.60&&overlap<29&&leave.Child==null&&enter.Opacity>.999,
                        tag+" compact/preview preserves contrast without trailing labels "+hover);
                }
                Send(0,false);
                await CheckLocationTransitions(n,w,Send,Peek,tag);
            }
        }
    }
    static async Task CheckLocationTransitions(Window n,object w,Action<int,bool> send,Action<bool,bool> peek,string tag){
        int samples=0,off=0,escape=0,collision=0,flips=0;bool neck=false;
        string first="";
        var rate=new Samples();TimeSpan last=TimeSpan.MinValue;
        Rect R(string key)=>Region(w,key);
        bool Within(Rect a,Point p){
            if(a.IsEmpty)return false;
            double r=a.Height*.5;
            double x=Math.Clamp(p.X,a.Left+r,Math.Max(a.Left+r,a.Right-r));
            return (p-new Point(x,a.Top+r)).Length<=r+.28;
        }
        void Sample(object? s,EventArgs a){
            if(a is not RenderingEventArgs e||last==e.RenderingTime)return;
            last=e.RenderingTime;
            var rects=new[]{R("Near"),R("Far"),R("Third")};
            var icons=new[]{R("MicIcon"),R("CamIcon"),R("LocationIcon")}.Where(r=>!r.IsEmpty).ToArray();
            if(rects.All(r=>r.IsEmpty))return;
            if((double)Member(w,"Progress") is >0 and <1)rate.Tick();
            samples++;neck|=(bool)Member(w,"HasNeck");
            if(rects.Any(r=>!r.IsEmpty&&(r.Left<-.02||r.Right>n.ActualWidth+.01||r.Top<-.01||!double.IsFinite(r.Width+r.Height))))off++;
            if(icons.Zip(icons.Skip(1),(a,b)=>b.Left-a.Right).Any(g=>g<-.02))collision++;
            if(icons.Any(i=>new[]{1,-1}.Any(d=>!rects.Any(r=>Within(r,Middle(i)+new Vector(d*.5*i.Width,.34*i.Height))))))escape++;
            if(first.Length==0&&off+escape+collision>0)first=" Bad geometry "+string.Join(" / ",rects.Concat(icons));
        }
        CompositionTarget.Rendering+=Sample;
        try{
            foreach(var bits in new[]{4,5,7,6,4,7,3,5,1,4,2,7}){
                rate.Start();send(bits,true);await Task.Delay(bits==4?322:275);
            }
            rate.Start();peek(true,true);await Task.Delay(418);
            foreach(var bits in new[]{3,7,4}){rate.Start();send(bits,true);await Task.Delay(285);}
            rate.Start();peek(false,true);await Task.Delay(388);
            foreach(var bits in new[]{1,7,4,3,6,5,7,0,4,7,2,4,6,1,7,4}){
                var before=R("Near");rate.Start();send(bits,true);flips++;
                if(flips%3==0)peek(flips%6==3,true);
                var after=R("Near");
                if(!before.IsEmpty&&(after.IsEmpty||Math.Abs(before.Width-after.Width)>1.1))throw new Exception(tag+" discontinuous interruption "+before+" -> "+after);
                await Task.Delay(20+flips*17%81);
            }
            rate.Start();peek(false,true);send(7,true);await Task.Delay(470);
            Yes(Math.Abs(R("Near").Width-76)<.01&&R("Far").IsEmpty&&R("Third").IsEmpty&&
                !R("LocationIcon").IsEmpty,tag+" interrupted motion resolves to triple");
            rate.Start();send(0,true);await Task.Delay(430);
        }finally{CompositionTarget.Rendering-=Sample;}
        rate.Report("location-"+tag);
        Log($"BOUND {tag} frames={samples} overflow={off} escape={escape} overlap={collision} reversals={flips}"+first);
        Yes(neck&&samples>50&&off+escape+collision==0,tag+" no out-of-bounds, unbacked or colliding glyphs");
        Yes(R("Near").IsEmpty&&R("Far").IsEmpty&&R("Third").IsEmpty&&R("LocationIcon").IsEmpty&&
            !((UIElement)w).IsHitTestVisible&&!(bool)Get(w,"queued"),tag+" cleanup leaves no hover or paint subscription");
    }
}
