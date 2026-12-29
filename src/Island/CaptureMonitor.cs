namespace Island;

// One MTA watcher per process, shared by all displays. Acquisition and UAC
// waits never run on the WPF thread. The UI receives only changed snapshots.
internal sealed class CaptureMonitor : IDisposable
{
    readonly CancellationTokenSource stop=new();
    readonly SemaphoreSlim wake=new(0,1);
    readonly object gate=new();
    readonly Action<PrivacyState> publish;
    readonly LocationActivity location;
    readonly LocationBadge badge;
    CameraActivity? activity;
    PrivacyState? previous;
    CaptureGroup cameras;
    long refreshAt,retryAt;
    int restart;

    internal CaptureMonitor(Action<PrivacyState> publish){
        this.publish=publish;
        badge=new LocationBadge(Signal);
        // Consent changes wake both readers immediately. The badge timer
        // covers one-shot use that never reaches the registry.
        location=new LocationActivity(()=>{badge.Reconnect();Signal();});
        _=Task.Run(Observe);
    }
    internal void Reconnect(){
        badge.Reconnect();
        Interlocked.Exchange(ref restart,1);
        Signal();
    }
    void Signal(){try{wake.Release();}catch(SemaphoreFullException){}}
    void Check(bool force){
        if(stop.IsCancellationRequested)return;
        long now=Environment.TickCount64;
        if(force||now>=refreshAt){
            cameras=CameraDevices.Read();
            refreshAt=now+1800;
        }
        var video=cameras with {
            Active=activity?.Streaming==true&&!cameras.Off&&cameras.Total>0,
            ActivityKnown=activity?.Online==true
        };
        var snapshot=new PrivacyState(CaptureInputs.Read(),video){LocationActive=location.Read(force)||badge.Active};
        if(previous==snapshot)return;
        previous=snapshot;
        publish(snapshot);
    }
    async Task Observe(){
        var token=stop.Token;
        try{
            while(!token.IsCancellationRequested){
                bool reset=Interlocked.Exchange(ref restart,0)!=0;
                lock(gate){
                    if(reset||activity?.Online!=true&&Environment.TickCount64>=retryAt){
                        activity?.Dispose();
                        activity=new CameraActivity();
                        activity.Changed+=Signal;
                        activity.Start();
                        retryAt=Environment.TickCount64+15000;
                    }
                    Check(reset);
                }
                await wake.WaitAsync(370,token).ConfigureAwait(false);
            }
        }catch(OperationCanceledException) when(token.IsCancellationRequested){}
        finally{badge.Dispose();lock(gate){location.Dispose();activity?.Dispose();activity=null;}}
    }

    internal Task<string?> Switch(bool camera,bool disable)=>Task.Run(async()=>{
        var token=stop.Token;
        token.ThrowIfCancellationRequested();
        // Re-check the most recent devices. Do not reverse the requested
        // direction if another app has changed the state since mouse-down.
        lock(gate){
            var group=camera?CameraDevices.Read():CaptureInputs.Read();
            if(!group.CanChange){Check(true);return "设备已变更，请重新检查";}
            if(group.Matches(disable)){Check(true);return null;}
            if(!disable&&!group.Off){Check(true);return "设备状态已变更，请重新确认";}
            if(!camera){
                CaptureInputs.SetMuted(disable);
                Check(false);
                return previous?.Input.Matches(disable)==true?null:"未能切换全部麦克风，请检查系统输入";
            }
        }
        // Continue tracking microphone use while UAC is open.
        string? error=await CameraDevices.Change(disable,token).ConfigureAwait(false);
        lock(gate){Check(true);}
        Reconnect();
        return error;
    });
    public void Dispose()=>stop.Cancel();
}
