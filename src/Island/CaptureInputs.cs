using System.Runtime.InteropServices;
using static Island.WindowsBridge.MuteReader;

namespace Island;

// A controller never infers hardware state from an earlier click. In particular
// an active capture session can stay open while its input endpoint is muted.
internal readonly record struct CaptureGroup(int Total,int Blocked,int Failed,bool Active)
{
    public bool CanChange=>Total>0&&Failed==0;
    public bool Off=>CanChange&&Blocked==Total;
    public bool ActivityKnown {get;init;}=true;
    public bool Matches(bool disable)=>CanChange&&(disable?Off:Blocked==0);
    public static CaptureGroup Unknown=>new(0,0,1,false){ActivityKnown=false};
}
internal readonly record struct PrivacyState(CaptureGroup Input,CaptureGroup Camera)
{
    internal bool LocationActive {get;init;}
}

internal static class CaptureInputs
{
    [ComImport,Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager
    {
        void GetAudioSessionControl(IntPtr id,int flags,out IntPtr control);
        void GetSimpleAudioVolume(IntPtr id,int flags,out IntPtr volume);
        void GetSessionEnumerator(out ISessions sessions);
    }
    [ComImport,Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions
    {
        void GetCount(out int count);
        void GetSession(int index,out ISession session);
    }
    [ComImport,Guid("F4B1A599-7266-4319-A8CA-E70ACB11E8CD"),InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISession { void GetState(out int state); }

    // No IAudioClient, stream, sample buffer, process names or audio data.
    // Always use capture (1) and never the default render (0) endpoint.
    static bool Active(IDevice device){
        var iid=typeof(IManager).GUID;
        device.Activate(ref iid,23,IntPtr.Zero,out var raw);
        try{
            ((IManager)raw).GetSessionEnumerator(out var list);
            try{
                list.GetCount(out int count);
                for(int i=0;i<count;i++){
                    list.GetSession(i,out var session);
                    try{session.GetState(out int state);if(state==1)return true;}
                    finally{Marshal.ReleaseComObject(session);}
                }
            }finally{Marshal.ReleaseComObject(list);}
        }finally{Marshal.ReleaseComObject(raw);}
        return false;
    }
    internal static CaptureGroup Read()=>Inspect(null);
    internal static CaptureGroup SetMuted(bool muted)=>Inspect(muted);
    static CaptureGroup Inspect(bool? change){
        int total=0,muted=0,failed=0;
        bool active=false,known=true;
        IDevices? devices=null;
        IDeviceCollection? inputs=null;
        try{
            devices=(IDevices)new DeviceEnumerator();
            devices.EnumAudioEndpoints(1,1,out inputs); // eCapture, DEVICE_STATE_ACTIVE
            inputs.GetCount(out total);
            for(int i=0;i<total;i++){
                IDevice? input=null;
                try{
                    inputs.Item(i,out input);
                    if(!active){
                        try{active=Active(input);}catch{known=false;}
                    }
                    var iid=typeof(IVolume).GUID;
                    input.Activate(ref iid,23,IntPtr.Zero,out var raw);
                    try{
                        var endpoint=(IVolume)raw;
                        endpoint.GetMute(out bool current);
                        if(change.HasValue&&change.Value!=current){
                            endpoint.SetMute(change.Value,IntPtr.Zero);
                            endpoint.GetMute(out current);
                        }
                        if(current)muted++;
                    }finally{Marshal.ReleaseComObject(raw);}
                }catch{failed++;if(input==null)known=false;}
                finally{if(input!=null)Marshal.ReleaseComObject(input);}
            }
            return new CaptureGroup(total,muted,failed,active){ActivityKnown=known||active};
        }catch{return CaptureGroup.Unknown;}
        finally{
            if(inputs!=null)Marshal.ReleaseComObject(inputs);
            if(devices!=null)Marshal.ReleaseComObject(devices);
        }
    }
}
