using Microsoft.Win32;
using Microsoft.Win32.SafeHandles;
using System.Runtime.InteropServices;
using System.Security;

namespace Island;

// All times used for persistence come from the monotonic clock. Wall time is
// used only for recognizing a *new* short access between two notifications.
// A permission setting alone and historical usage never light the indicator.
internal sealed class LocationPulse
{
    const long ReadableMs=1200,RecentTicks=2*TimeSpan.TicksPerSecond;
    long floor,visibleUntil;
    bool active,initialized;
    internal bool Visible(long tick)=>active||tick<visibleUntil;
    internal bool Update(bool available,bool open,long ended,long utc,long tick,bool reset){
        if(!available){
            initialized=active=false;visibleUntil=0;floor=utc;
            return false;
        }
        bool baseline=!initialized||reset||utc+RecentTicks<floor;
        if(baseline){
            visibleUntil=0;active=false;floor=utc;
        }
        // A one-shot lookup can start and stop between two scans. A stop
        // belonging to an already observed long use must not replay it.
        bool shortUse=!baseline&&!active&&!open&&ended>floor&&ended<=utc&&utc-ended<=RecentTicks;
        if(open&&!active||shortUse)visibleUntil=tick+ReadableMs;
        active=open;initialized=true;
        floor=Math.Max(floor,Math.Min(utc,ended));
        return Visible(tick);
    }
}

// One read-only subscription for the current Windows user's location capability.
// It does not start a geolocator or read positions. Subkey names are discarded
// during the scan. Only an aggregate activity flag and a timestamp survive it.
internal sealed class LocationActivity : IDisposable
{
    const string Key=@"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\location";
    const uint Name=1,LastSet=4,ThreadAgnostic=0x10000000;
    [DllImport("advapi32.dll",ExactSpelling=true)]
    static extern int RegNotifyChangeKeyValue(SafeRegistryHandle key,bool tree,uint flags,SafeWaitHandle signal,bool asyncCall);
    readonly LocationPulse pulse=new();
    readonly AutoResetEvent changed=new(false);
    readonly RegisteredWaitHandle registration;
    readonly Action wake;
    RegistryKey? root;
    long retryAt,notBefore;
    bool armed,reset=true;
    int notified,disposed;

    internal LocationActivity(Action wake){
        this.wake=wake;
        registration=ThreadPool.RegisterWaitForSingleObject(changed,static (obj,_)=>{
            var self=(LocationActivity)obj!;
            if(Volatile.Read(ref self.disposed)!=0)return;
            Interlocked.Exchange(ref self.notified,1);
            self.wake();
        },this,Timeout.Infinite,false);
    }

    internal static bool InUse(long start,long stop,long boot,long utc)=>
        start>0&&stop==0&&start>=boot&&start<=utc;

    static bool Unavailable(Exception error)=>error is IOException or UnauthorizedAccessException or
        SecurityException or ObjectDisposedException or System.ComponentModel.Win32Exception;
    static bool Denied(RegistryKey? node)=>
        node?.GetValue("Value",null,RegistryValueOptions.DoNotExpandEnvironmentNames) is string text&&
        text.Equals("Deny",StringComparison.OrdinalIgnoreCase);

    struct Reading
    {
        internal long End;
        internal bool Active;
        internal void Collect(RegistryKey parent,long boot,long utc,bool packaged){
            foreach(var name in parent.GetSubKeyNames()){
                if(packaged&&name.Equals("NonPackaged",StringComparison.OrdinalIgnoreCase))continue;
                try{
                    using var item=parent.OpenSubKey(name,false);
                    if(item?.GetValue("LastUsedTimeStart",null,RegistryValueOptions.DoNotExpandEnvironmentNames) is not long start||
                       start<=0||start<boot||start>utc||
                       item.GetValue("LastUsedTimeStop",null,RegistryValueOptions.DoNotExpandEnvironmentNames) is not long stop)continue;
                    if(InUse(start,stop,boot,utc)){
                        if(!Denied(item))Active=true;
                    }else if(stop>=start&&stop<=utc&&stop>End&&utc-stop<=2*TimeSpan.TicksPerSecond&&!Denied(item)){
                        End=stop;
                    }
                }catch(Exception e)when(Unavailable(e)){ /* a removed or unreadable app must not hide its peers */ }
            }
        }
    }

    // Called only by CaptureMonitor under its existing background lock.
    // Re-arm before scanning so a change during the scan triggers another pass.
    internal bool Read(bool force){
        if(Volatile.Read(ref disposed)!=0)return false;
        long tick=Environment.TickCount64;
        if(!force&&(tick<notBefore||tick<retryAt&&Volatile.Read(ref notified)==0))
            return pulse.Visible(tick);
        if(Interlocked.Exchange(ref notified,0)!=0)armed=false;
        long utc=DateTime.UtcNow.ToFileTimeUtc();
        notBefore=tick+65;
        try{
            root??=Registry.CurrentUser.OpenSubKey(Key,false);
            if(root==null){
                retryAt=tick+4500;reset=true;
                return pulse.Update(false,false,0,utc,tick,true);
            }
            if(!armed)armed=RegNotifyChangeKeyValue(root.Handle,true,Name|LastSet|ThreadAgnostic,changed.SafeWaitHandle,true)==0;
            using var machine=Registry.LocalMachine.OpenSubKey(Key,false);
            bool available=!Denied(machine)&&!Denied(root);
            var result=new Reading();
            if(available){
                long boot=utc-tick*TimeSpan.TicksPerMillisecond;
                result.Collect(root,boot,utc,true);
                using var desktop=root.OpenSubKey("NonPackaged",false);
                if(desktop!=null&&!Denied(desktop))result.Collect(desktop,boot,utc,false);
            }
            // Periodic repair also handles a service restart or machine policy
            // change. The normal 370 ms capture loop only checks fields above.
            retryAt=tick+(armed?(result.Active?3500:60000):1250);
            bool show=pulse.Update(available,result.Active,result.End,utc,tick,reset||force);
            reset=false;
            return show;
        }catch(Exception e)when(Unavailable(e)||e is EntryPointNotFoundException or DllNotFoundException){
            root?.Dispose();root=null;armed=false;reset=true;retryAt=tick+5000;notBefore=tick+1000;
            return pulse.Update(false,false,0,utc,tick,true);
        }
    }
    public void Dispose(){
        if(Interlocked.Exchange(ref disposed,1)!=0)return;
        registration.Unregister(null);
        root?.Dispose();root=null;
        changed.Dispose();
    }
}
