using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

static partial class Integration
{
    // Advance the actual WPF shell and water clocks deterministically. Render
    // just the in-memory fixture, without taking any pixels from the desktop.
    static void WaterReturn(Window[] peers,Action<int,bool> send){
        var prefs=Get(peers[0],"prefs");
        var errors=new List<string>();
        bool animation=SystemParameters.ClientAreaAnimation&&!SystemParameters.HighContrast;
        void Require(bool condition,string label){
            if(condition)Log("OK "+label);
            else {errors.Add(label);Log("FAIL "+label);}
        }
        foreach(var n in peers){
            var w=Get(n,"water");
            var layer=(DrawingGroup)Get(Get(w,"art"),"Layer");
            var frame=(Grid)Get(n,"frame");
            double Edge()=>(double)Get(w,"edge");
            var dpi=(int)VisualTreeHelper.GetDpi(n).PixelsPerInchX;
            void Peek(bool on,bool animate){
                n.GetType().GetField("peek",Access)!.SetValue(n,on);
                Call(n,"Draw",animate,false);n.UpdateLayout();
            }
            Rect R(string name)=>Region(w,name);
            void Sample(double ms,double waterTime=324){
                int shellTime=(int)Get(n,"motionMs");
                if(shellTime>0)Call(n,"PaintOutline",Math.Min(1,ms/shellTime));
                Call(w,"MoveTo",Math.Min(1,ms/waterTime));Call(w,"PaintNow");
            }
            foreach(bool floating in new[]{true,false}){
                var tag=(floating?"capsule":"waterfall")+"-"+dpi;
                prefs.GetType().GetProperty("Floating",Access)!.SetValue(prefs,floating);
                send(7,false);Peek(true,false);
                var first=R("Near");var second=R("Far");var third=R("Third");
                Log($"GEOMETRY {tag} {first} / {second} / {third}");
                Require(first.Size==new Size(40,40)&&first.Size==second.Size&&second.Size==third.Size,tag+" preview three equal circles");
                Require(R("MicIcon").Width==20&&R("CamIcon").Width==20&&R("LocationIcon").Width==20,tag+" preview three equal icons");
                Require(Math.Abs((third.Left-second.Right)-(second.Left-first.Right))<.01,tag+" preview equal spacing");
                Require(first.Top==second.Top&&second.Top==third.Top&&third.Right<n.ActualWidth-2,tag+" aligned, unclipped preview");
                if(!animation)continue;
                foreach(int mask in new[]{2,6,3,7,0,4,1,5}){
                    send(mask,false);Peek(true,false);Peek(false,true);
                    int[] times={0,34,56,72,88,103,117,131,145,158,171,184,197,210,223,238,252,267,287,303,324};
                    string file=tag+"-"+mask;
                    var vis=new DrawingVisual();
                    using(var ctx=vis.RenderOpen()){
                        for(int i=0;i<times.Length;i++){
                            Sample(times[i]);
                            var loc=new Point(i%3*172,i/3*59);
                            ctx.PushClip(new RectangleGeometry(new Rect(loc,new Size(171,58))));
                            ctx.DrawRectangle(Brushes.LightSteelBlue,null,new Rect(loc,new Size(171,58)));
                            ctx.PushTransform(new TranslateTransform(loc.X+16-Edge(),loc.Y+2));
                            ctx.DrawDrawing(layer.CloneCurrentValue());
                            if(frame.Clip!=null)ctx.DrawGeometry(Brushes.Black,null,frame.Clip.CloneCurrentValue());
                            ctx.Pop();ctx.Pop();
                        }
                    }
                    if(n==peers[0]&&floating){
                        var img=new RenderTargetBitmap(3*172*2,7*59*2,192,192,PixelFormats.Pbgra32);
                        img.Render(vis);
                        var enc=new PngBitmapEncoder();enc.Frames.Add(BitmapFrame.Create(img));
                        using var f=File.Create(Path.Combine(root,file+".png"));enc.Save(f);
                    }
                    // Look through a band above the glyphs, inside the
                    // converging caps. Independent circular rims show up as
                    // a bright stripe in an otherwise continuous surface.
                    if((mask&2)!=0){
                        var pixels=new byte[176*64*4];int bad=0,covered=0,worst=0;
                        for(int ms=135;ms<=305;ms+=3){
                            Sample(ms);
                            Rect near=R("Near"),end=(mask&4)==0?R("Far"):R("Third");
                            if(end.IsEmpty)continue;
                            var center=Middle(near);double radius=near.Height/2;
                            double right=Middle(end).X;
                            if(right>near.Right+.015||right<near.Right-radius+1.5)continue;
                            var visual=new DrawingVisual();
                            using(var dc=visual.RenderOpen()){
                                dc.PushTransform(new TranslateTransform(2-near.Left,16-center.Y));
                                dc.DrawDrawing(layer);dc.Pop();
                            }
                            var bmp=new RenderTargetBitmap(176,64,192,192,PixelFormats.Pbgra32);
                            bmp.Render(visual);bmp.CopyPixels(pixels,176*4,0);covered++;
                            int start=(int)Math.Ceiling((near.Width-radius+2)*2);
                            int finish=(int)Math.Floor((right-near.Left+2+radius*.36)*2);
                            int peak=0;
                            for(int line=9;line<=11;line++){
                                for(int xx=start;xx<=finish;xx++) {
                                    int offset=(line*176+xx)*4;
                                    peak=Math.Max(peak,pixels[offset+1]);
                                    if(pixels[offset+3]<245)peak=255;
                                }
                            }
                            worst=Math.Max(worst,peak);
                            if(peak>24)bad++;
                        }
                        Log($"JOIN {file} frames={covered} strayRim={bad} maxGreen={worst}");
                        Require(covered>=8&&bad==0,file+" no inner stroke through camera group");
                    }
                    Peek(false,false);
                    Require(!R("CamIcon").IsEmpty==((mask&2)!=0)&&R("Third").IsEmpty&&R("Far").IsEmpty,file+" camera settles");
                }
                // Exercise delivery of the asynchronous camera state while
                // the shell and the satellite clocks are both in flight.
                int frames=0,overlap=0,unbacked=0,overrun=0,jump=0,reappeared=0;
                string firstFailure="";
                var micButton=(Button)Get(w,"mic");var camButton=(Button)Get(w,"cam");
                void Probe(string scenario,bool closing){
                    frames++;
                    var parts=new[]{R("Near"),R("Far"),R("Third")};
                    var icons=new[]{R("MicIcon"),R("CamIcon"),R("LocationIcon")}.Where(b=>!b.IsEmpty&&b.Width>4.5).ToArray();
                    bool Covered(Point p,Rect rect){
                        if(rect.IsEmpty)return false;
                        double radius=rect.Height/2;
                        double x=Math.Clamp(p.X,rect.Left+radius,Math.Max(rect.Left+radius,rect.Right-radius));
                        return (p-new Point(x,rect.Top+radius)).Length<=radius+.12;
                    }
                    if(parts.Any(b=>!b.IsEmpty&&(b.Left<0||b.Right>n.ActualWidth||b.Top<0||!double.IsFinite(b.X+b.Width))))overrun++;
                    if(icons.Zip(icons.Skip(1),(left,right)=>right.Left-left.Right).Any(g=>g<-.01))overlap++;
                    foreach(var icon in icons){
                        if(new[]{-1,1}.Any(sign=>!parts.Any(p=>Covered(Middle(icon)+new Vector(sign*.49*icon.Width,.34*icon.Height),p))))unbacked++;
                    }
                    if(closing&&(micButton.IsHitTestVisible||camButton.IsHitTestVisible))reappeared++;
                    if(firstFailure==""&&overrun+overlap+unbacked+jump+reappeared>0)firstFailure=scenario+" "+string.Join("/",parts.Concat(icons));
                }
                foreach(int seed in new[]{0,1,4,5}){
                    foreach(bool starting in new[]{false,true}){
                        int from=seed|(starting?0:2),target=seed|(starting?2:0);
                        foreach(int changeAt in new[]{0,32,84,129,176,223,267}){
                            send(from,false);Peek(true,false);Peek(false,true);
                            Sample(changeAt,from==0?282:324);
                            var before=R("Near");send(target,true);Call(w,"PaintNow");
                            var after=R("Near");
                            if(!before.IsEmpty&&(after.IsEmpty||Math.Abs(before.Width-after.Width)>.08))jump++;
                            int window=(int)Get(n,"motionMs");
                            for(int step=0;step<=48;step++){
                                double t=step/48d;
                                if(window>0)Call(n,"PaintOutline",Math.Min(1,(changeAt+t*300)/window));
                                Call(w,"MoveTo",t);Call(w,"PaintNow");
                                Probe($"{from}>{target} at {changeAt} step {step}",true);
                            }
                            Peek(false,false);
                        }
                    }
                }
                foreach(int mask in new[]{2,3,6,7}){
                    send(mask,false);Peek(true,false);
                    for(int turn=0;turn<16;turn++){
                        bool entering=(turn&1)==1;
                        Peek(entering,true);int stop=5+(turn*11)%33;
                        for(int step=0;step<=stop;step++){
                            Sample(step*5,entering?368:324);Probe($"reverse {mask}/{turn}/{step}",!entering);
                        }
                        if(turn%4==0)send(mask^2,true);
                        if(turn%4==2)send(mask,true);
                    }
                    Peek(false,false);
                }
                Log($"BURST {tag} frames={frames} overlap={overlap} unbacked={unbacked} overflow={overrun} jump={jump} phantom={reappeared} {firstFailure}");
                Require(overlap+unbacked+overrun+jump+reappeared==0,tag+" interrupted return and camera changes stay inside silhouette");
            }
        }
        if(errors.Count>0)throw new Exception(string.Join(", ",errors));
    }
}
