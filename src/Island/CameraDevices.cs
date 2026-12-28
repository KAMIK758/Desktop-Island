using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Island;

// The report source and power switch have different jobs. A started device
// is merely available. Only a stream report means a camera is in use.
internal static class CameraDevices
{
    const string Cameras="{ca3e7ab9-b4c3-4ae6-8251-579ef933890f}";
    const int NoMoreItems=259,Present=2,Started=8,HasProblem=0x400,Disabled=22;

    [StructLayout(LayoutKind.Sequential)]
    struct DeviceInfo { public int Size;public Guid Class;public uint Instance;public nint Reserved; }
    [DllImport("setupapi.dll",SetLastError=true,ExactSpelling=true)]
    static extern nint SetupDiGetClassDevsW(ref Guid deviceClass,nint enumerator,nint parent,uint flags);
    [DllImport("setupapi.dll",SetLastError=true)]
    static extern bool SetupDiEnumDeviceInfo(nint set,int index,ref DeviceInfo data);
    [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(nint set);
    [DllImport("cfgmgr32.dll")] static extern int CM_Get_DevNode_Status(out int status,out int problem,uint node,int flags);

    internal static CaptureGroup Read(){
        var cls=new Guid(Cameras);
        nint set=SetupDiGetClassDevsW(ref cls,0,0,Present);
        if(set==-1)return CaptureGroup.Unknown;
        try{
            int total=0,blocked=0,failed=0;
            var item=new DeviceInfo{Size=Marshal.SizeOf<DeviceInfo>()};
            while(SetupDiEnumDeviceInfo(set,total,ref item)){
                total++;
                if(item.Class!=cls||CM_Get_DevNode_Status(out int status,out int issue,item.Instance,0)!=0){failed++;continue;}
                if((status&HasProblem)!=0){
                    if(issue==Disabled)blocked++;
                    else failed++;
                }else if((status&Started)==0)failed++;
            }
            if(Marshal.GetLastWin32Error()!=NoMoreItems)return CaptureGroup.Unknown;
            return new CaptureGroup(total,blocked,failed,false);
        }finally{SetupDiDestroyDeviceInfoList(set);}
    }

    // Only the Windows device tool requests elevation. There is no elevated
    // island, custom executable, shell script, force, reboot or arbitrary ID.
    internal static ProcessStartInfo Command(bool disable){
        var command=new ProcessStartInfo(Path.Combine(Environment.SystemDirectory,"pnputil.exe")){
            UseShellExecute=true,Verb="runas",WindowStyle=ProcessWindowStyle.Hidden,
            WorkingDirectory=Environment.SystemDirectory
        };
        command.ArgumentList.Add(disable?"/disable-device":"/enable-device");
        command.ArgumentList.Add("/class");
        command.ArgumentList.Add(Cameras);
        command.ArgumentList.Add("/connected");
        return command;
    }

    internal static async Task<string?> Change(bool disable,CancellationToken token){
        try{
            token.ThrowIfCancellationRequested();
            using var job=Process.Start(Command(disable));
            if(job==null)return "未能启动 Windows 设备管理工具";
            await job.WaitForExitAsync(token).ConfigureAwait(false);
            for(int i=0;i<16;i++){
                token.ThrowIfCancellationRequested();
                if(Read().Matches(disable))return null;
                await Task.Delay(170,token).ConfigureAwait(false);
            }
            return job.ExitCode==3010?"摄像头状态待重启确认":"未能切换全部摄像头，请检查设备管理器";
        }catch(Win32Exception e) when(e.NativeErrorCode==1223){
            return "已取消摄像头切换";
        }catch(OperationCanceledException){throw;}
        catch{return "未能切换摄像头，请检查管理员许可";}
    }
}
