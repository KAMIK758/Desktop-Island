namespace Island;
internal partial class Notch
{
    readonly WaterDrops water=new();
    PrivacyState privacy;
    CaptureMonitor? captureMonitor;
    bool switchingInput,switchingCamera;
    internal Action<bool,bool>? privacyTestRequest=null;

    void StartPrivacy(){
        if(leader==this&&!closing)captureMonitor??=new CaptureMonitor(state=>Ui(()=>SetPrivacy(state,true)));
    }

    // All monitors reflect the same Windows state but retain independent hover views.
    void SetPrivacy(PrivacyState next,bool motion){
        if(closing)return;
        leader.privacy=next;
        Each(n=>n.SyncPrivacy(motion));
    }
    void SyncPrivacy(bool motion){
        var state=leader.privacy;
        bool preview=shape==Shape.Peek;
        bool normal=(shape is Shape.Compact or Shape.Alerts)&&desktop is not (Desktop.Full or Desktop.Moving);
        water.Show(state,preview,normal,leader.switchingInput,leader.switchingCamera,motion&&Animate);
    }
    async void TogglePrivacy(bool camera){
        if(closing||shape!=Shape.Peek||opened||modal||dragging)return;
        var state=camera?leader.privacy.Camera:leader.privacy.Input;
        if(!state.CanChange||(camera?leader.switchingCamera:leader.switchingInput))return;
        bool disable=!state.Off;
        if(test){leader.privacyTestRequest?.Invoke(camera,disable);return;}
        if(leader.captureMonitor==null)return;
        if(camera)leader.switchingCamera=true;else leader.switchingInput=true;
        Each(n=>n.SyncPrivacy(true));
        try{
            string? issue=await leader.captureMonitor.Switch(camera,disable);
            if(issue!=null&&!leader.closing)leader.Notify(issue,"",1);
        }catch(OperationCanceledException){}
        catch{if(!leader.closing)leader.Notify("设备未能切换，请检查系统设置","",1);}
        finally{
            if(camera)leader.switchingCamera=false;else leader.switchingInput=false;
            if(!leader.closing)Each(n=>n.SyncPrivacy(true));
        }
    }
}
