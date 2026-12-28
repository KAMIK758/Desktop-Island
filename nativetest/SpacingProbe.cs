using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Collections.Generic;
using System.Text.Json;
using System.Windows;

static partial class Integration
{
    // Repeat the exact same synthetic tick sequence on both releases. This
    // measures the curve, not renderer throughput. Use --rhythm-bench separately.
    static void SpacingProbe(Window main){
        var type=main.GetType();
        var outline=Get(main,"start").GetType();
        object Box(double w,double h,double round)=>Activator.CreateInstance(outline,w,h,round,1d)!;
        var timing=type.GetNestedType("FrameTiming",BindingFlags.NonPublic);
        var clock=timing!=null?Activator.CreateInstance(timing):null;
        var reset=timing?.GetMethod("Reset",Access)!.CreateDelegate<Action<double,double>>(clock);
        var sample=timing?.GetMethod("Read",Access)!.CreateDelegate<Func<double,double,double>>(clock);
        var field=type.GetField("shape",Access)!;
        Func<double,double> Axis(string key){
            var axis=Get(main,key);
            return axis.GetType().GetMethod("At",Access)!.CreateDelegate<Func<double,double>>(axis);
        }
        var records=new List<object>();
        int checks=0,missed=0;
        foreach(bool floating in new[]{true,false})
        foreach(var (label,shape,ax,ay,bx,by) in new (string,string,double,double,double,double)[]{
            ("hover","Peek",366,38,414,176),("open","Panel",414,176,414,314),
            ("close","Compact",414,314,366,38),("settings","Panel",366,38,414,502),
            ("return","Compact",414,502,366,38)}){
            var from=Box(ax,ay,floating||label is "close" or "return"?1:0);
            var to=Box(bx,by,floating||shape=="Panel"?1:0);
            field.SetValue(main,Enum.Parse(field.FieldType,shape));
            Call(main,"PlanMotion",from,to,0d,0d);
            double length=(int)Get(main,"motionMs");
            var x=Axis("horizontal");var y=Axis("vertical");
            foreach(int hz in new[]{60,75,90,100,120,144,165,180,210,240,360,480})
            foreach(string pattern in new[]{"even","layout","skip","jitter","handoff"}){
                const double lead=4.5;
                reset?.Invoke(length,lead);
                double raw=lead,step=1000d/hz;
                double lastX=ax,lastY=ay,leap=0,opening=0,reached=0,prior=0;
                int k=0;
                for(;;k++){
                    double dt=k==0?0:step;
                    if(k>0){
                        if(k==4&&pattern=="skip")dt*=3;
                        if(k>=5&&pattern=="handoff")dt*=1.43;
                        if(pattern=="jitter")dt*=(k%4) switch{0=>.87,1=>1.27,2=>.92,_=>.94};
                        raw+=dt+(pattern=="layout"&&k==1?20:0);
                    }
                    double p=Math.Clamp(raw/length,0,1);
                    double q=sample?.Invoke(p,dt)??p;
                    if(!double.IsFinite(q)||q<prior||q>1)throw new Exception("progress");
                    double tx=x(q),ty=y(q);
                    double max=Math.Max(Math.Abs(tx-lastX),Math.Abs(ty-lastY));
                    leap=Math.Max(leap,max);
                    if(k<4)opening=Math.Max(opening,Math.Abs(ty-lastY));
                    if(reached==0&&(ty-ay)/(by-ay)>=.90)reached=raw;
                    lastX=tx;lastY=ty;prior=q;checks++;
                    if(p>=1)break;
                    if(k>1200)throw new Exception("length");
                }
                if(Math.Abs(lastX-bx)>.001||Math.Abs(lastY-by)>.001||reached==0||prior!=1)missed++;
                records.Add(new{label,floating,hz,pattern,length,leap,opening,reached});
            }
        }
        File.WriteAllText(Path.Combine(root,"profiles.json"),JsonSerializer.Serialize(records));
        Log($"SPACING curves={records.Count} steps={checks} badEnds={missed} correction={timing!=null}");
        Yes(records.Count==600&&checks>12000&&missed==0,"a fixed time sequence reaches every destination");
    }
}
