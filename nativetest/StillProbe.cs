using System;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using System.Diagnostics;
using System.Threading.Tasks;
using System.Runtime.InteropServices;

static partial class Integration {
    [DllImport("psapi.dll")]
    static extern bool GetProcessMemoryInfo(nint process,byte[] bytes,int size);
    // Same standalone UI workload for two builds. No live media, chats, or Codex queries.
    static async Task StillProbe(Window main){
        await Task.Delay(800);
        var peers=((System.Collections.IEnumerable)Get(main,"members")).Cast<Window>().ToArray();
        var settings=Get(main,"prefs");
        settings.GetType().GetProperty("Floating")!.SetValue(settings,true);
        foreach(var w in peers){
            var f=w.GetType().GetField("desktop",Access)!;
            f.SetValue(w,Enum.Parse(f.FieldType,"Normal"));
            Call(w,"Draw",false,false);w.UpdateLayout();
        }
        var edge=(DispatcherTimer)Get(main,"edgeWatch");
        var tick=(DispatcherTimer)Get(main,"tick");
        int checks=0,slow=0;
        edge.Tick+=(_,_)=>checks++;
        tick.Tick+=(_,_)=>slow++;
        edge.Start();tick.Start();
        // Warm up both WPF and the JIT before measurement.
        await Task.Delay(4000);
        using var process=Process.GetCurrentProcess();
        var buf=new byte[96];
        double Memory()=>GetProcessMemoryInfo(process.Handle,buf,buf.Length)?BitConverter.ToInt64(buf,80)/1048576.0:0;
        double sum=0;
        var start=process.TotalProcessorTime;
        checks=slow=0;
        var watch=Stopwatch.StartNew();
        for(int i=0;i<24;i++){await Task.Delay(1000);sum+=Memory();}
        edge.Stop();tick.Stop();
        Log($"screens={peers.Length} seconds={watch.Elapsed.TotalSeconds:F2} edgeTicks={checks} maintenanceTicks={slow} cpuMs={(process.TotalProcessorTime-start).TotalMilliseconds:F1} meanPrivateMiB={sum/24:F2}");
        Yes(peers.All(w=>Get(w,"shape").ToString()=="Compact"&&!(bool)Get(w,"glint").GetType().GetProperty("Moving")!.GetValue(Get(w,"glint"))!), "Static compact weather without moving light");
    }
}
