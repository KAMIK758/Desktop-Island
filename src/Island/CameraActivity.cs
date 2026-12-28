using System.Runtime.InteropServices;
using System.Text;

namespace Island;

// Match the Windows SDK mfidl.h vtable order. The callback consumes activity
// metadata only. No camera stream, preview, file, process ID or application name.
[ComVisible(true),Guid("DE5072EE-DBE3-46DC-8A87-B6F631194751"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISensorCallback
{
    [PreserveSig] int OnActivitiesReport(ISensorReports reports);
}
[ComImport,Guid("683F7A5E-4A19-43CD-B1A9-DBF4AB3F7777"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISensorReports
{
    void GetCount(out int count);
    void GetActivityReport(int index,out ISensorReport report);
}
[ComImport,Guid("3E8C4BE1-A8C2-4528-90DE-2851BDE5FEAD"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISensorReport
{
    void GetFriendlyName(IntPtr buffer,int length,out int written);
    void GetSymbolicLink([Out,MarshalAs(UnmanagedType.LPWStr)] StringBuilder buffer,int length,out int written);
    void GetProcessCount(out int count);
    void GetProcessActivity(int index,out ISensorProcess process);
}
[ComImport,Guid("39DC7F4A-B141-4719-813C-A7F46162A2B8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
public interface ISensorProcess
{
    void GetProcessId(out uint pid);
    void GetStreamingState([MarshalAs(UnmanagedType.Bool)] out bool streaming);
}
[ComVisible(true),ClassInterface(ClassInterfaceType.None)]
public sealed class CameraActivity : ISensorCallback,IDisposable
{
    [ComImport,Guid("D0CEF145-B3F4-4340-A2E5-7A5080CA05CB"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IMonitor { void Start(); void Stop(); }
    [DllImport("mfplat.dll")] static extern int MFStartup(uint version,int flags);
    [DllImport("mfplat.dll")] static extern int MFShutdown();
    [DllImport("mfsensorgroup.dll")] static extern int MFCreateSensorActivityMonitor(ISensorCallback callback,out IMonitor monitor);

    IMonitor? source;
    // Frame Server can send a separate callback for each camera. An idle
    // report for the USB camera must not erase the integrated camera's use.
    readonly HashSet<string> active=new(StringComparer.OrdinalIgnoreCase);
    bool started;
    int reports;
    volatile bool streaming,online;
    internal bool Streaming=>streaming;
    internal bool Online=>online;
    internal int Reports=>Volatile.Read(ref reports);
    internal event Action? Changed;

    internal bool Start(){
        if(source!=null)return online;
        try{
            Marshal.ThrowExceptionForHR(MFStartup(0x20070,1));started=true;
            Marshal.ThrowExceptionForHR(MFCreateSensorActivityMonitor(this,out source));
            source.Start();online=true;
            return true;
        }catch{Dispose();return false;}
    }
    static bool InUse(ISensorReport report){
        report.GetProcessCount(out int count);
        for(int index=0;index<count;index++){
            report.GetProcessActivity(index,out var process);
            try{
                process.GetStreamingState(out bool on);
                if(on)return true;
            }finally{Marshal.ReleaseComObject(process);}
        }
        return false;
    }
    public int OnActivitiesReport(ISensorReports items){
        try{
            items.GetCount(out int count);
            var changes=new List<(string Key,bool On)>(count);
            for(int i=0;i<count;i++){
                items.GetActivityReport(i,out var item);
                try{
                    var link=new StringBuilder(2048);
                    item.GetSymbolicLink(link,link.Capacity,out _);
                    changes.Add((link.ToString(),InUse(item)));
                }
                finally{Marshal.ReleaseComObject(item);}
            }
            bool changed;
            lock(active){
                foreach(var (key,on) in changes){
                    if(on)active.Add(key);else active.Remove(key);
                }
                changed=streaming!=(active.Count>0);
                streaming=active.Count>0;
            }
            Interlocked.Increment(ref reports);
            if(changed)Changed?.Invoke();
        }catch{online=false;}
        return 0;
    }
    public void Dispose(){
        online=false;
        if(source!=null){
            try{source.Stop();}catch{}
            Marshal.ReleaseComObject(source);source=null;
        }
        if(started){MFShutdown();started=false;}
        lock(active){active.Clear();streaming=false;}
    }
}
