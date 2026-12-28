using System.Windows.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media;
using MediaPlayer = Windows.Media.Playback.MediaPlayer;
using Windows.Media.Control;
using Windows.Storage.Streams;

namespace Island;

internal sealed partial class WindowsBridge
{
    // Private test harness only. Never select or control a user's current session.
    public void BindTest(GlobalSystemMediaTransportControlsSession? session) => Select(session);

    public Task OnlyMusic()
    {
        _ui = Dispatcher.CurrentDispatcher;
        return Task.Run(() => MusicLoop(_stop.Token));
    }
}

internal static class MediaDemo
{
    static readonly string Title = "灵动岛 · 界面联调";
    static readonly string Artist = "仅测试 Windows 媒体控件";
    static MediaInfo? current;
    static int received, previous, paused, started;

    public static void Run(bool isolated=false)
    {
        var ui = Dispatcher.CurrentDispatcher;
        ui.BeginInvoke(new Action(async () =>
        {
            try { await Verify(isolated); }
            catch (Exception e)
            {
                Console.WriteLine("Demo failed: " + e.GetType().Name + " " + e.HResult.ToString("X8") + "\n" + e.StackTrace);
                Environment.ExitCode = 1;
            }
            finally { ui.BeginInvokeShutdown(DispatcherPriority.Normal); }
        }));
        Dispatcher.Run();
    }

    static async Task Expect(string label, Func<bool> predicate)
    {
        for (int i = 0; i < 45; i++)
        {
            if (predicate()) { Console.WriteLine("PASS " + label); return; }
            await Task.Delay(100);
        }
        throw new Exception(label);
    }

    static async Task Verify(bool isolated)
    {
        var manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
        string marker=Guid.NewGuid().ToString("N");
        var existing=manager.GetSessions().Select(s=>s.SourceAppUserModelId).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!isolated&&existing.Count != 0) { Console.WriteLine("Busy, skipping."); return; }
        if(isolated)foreach(var item in manager.GetSessions()){
            try{
                if(item.SourceAppUserModelId.Contains("QQMusic",StringComparison.OrdinalIgnoreCase))
                    Console.WriteLine("QQ Music reports seek="+item.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled+
                        ", positive duration="+(item.GetTimelineProperties().EndTime>item.GetTimelineProperties().StartTime));
            }catch{}
        }
        using var player = new MediaPlayer(); // Metadata only; never set a source or call Play.
        player.CommandManager.IsEnabled = false;
        var control = player.SystemMediaTransportControls;
        using var store = new InMemoryRandomAccessStream();
        try
        {
            long repositioned=-1;
            control.PlaybackPositionChangeRequested+=(_,args)=>Interlocked.Exchange(ref repositioned,args.RequestedPlaybackPosition.Ticks);
            control.ButtonPressed += (s, ev) =>
            {
                switch (ev.Button)
                {
                    case SystemMediaTransportControlsButton.Next:
                        Interlocked.Increment(ref received); break;
                    case SystemMediaTransportControlsButton.Previous:
                        Interlocked.Increment(ref previous); break;
                    case SystemMediaTransportControlsButton.Pause:
                        Interlocked.Increment(ref paused); break;
                    case SystemMediaTransportControlsButton.Play:
                        Interlocked.Increment(ref started); break;
                }
            };
            control.IsPlayEnabled = control.IsPauseEnabled = control.IsNextEnabled = control.IsPreviousEnabled = true;
            control.IsEnabled = true;
            var updater = control.DisplayUpdater;
            updater.Type = MediaPlaybackType.Music;
            updater.MusicProperties.Artist = Artist;
            updater.MusicProperties.Title = Title;
            if(isolated)updater.MusicProperties.AlbumTitle=marker;
            var image = BitmapSource.Create(4,4,96,96,PixelFormats.Bgra32,null,Enumerable.Repeat((byte)255,64).ToArray(),16);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(image));
            using var stream = new MemoryStream();
            png.Save(stream);
            using var writer = new DataWriter(store);
            writer.WriteBytes(stream.ToArray());
            await writer.StoreAsync();
            await writer.FlushAsync();
            writer.DetachStream();
            store.Seek(0);
            updater.Thumbnail = RandomAccessStreamReference.CreateFromStream(store);
            updater.Update();
            control.UpdateTimelineProperties(new()
            {
                StartTime = TimeSpan.Zero, EndTime = TimeSpan.FromSeconds(150),
                MinSeekTime=TimeSpan.Zero, MaxSeekTime=TimeSpan.FromSeconds(150), Position=TimeSpan.FromSeconds(42)
            });
            if(isolated){
                control.PlaybackStatus=MediaPlaybackStatus.Paused;
                GlobalSystemMediaTransportControlsSession? mine=null;
                for(int i=0;i<40&&mine==null;i++){
                    await Task.Delay(100);
                    foreach(var item in manager.GetSessions()){
                        if(existing.Contains(item.SourceAppUserModelId))continue;
                        var meta=await item.TryGetMediaPropertiesAsync();
                        if(meta.AlbumTitle==marker&&meta.Artist==Artist&&meta.Title==Title){
                            mine=item;break;
                        }
                    }
                }
                if(mine==null)throw new InvalidOperationException("Test session not found");
                Console.WriteLine("PASS isolated Windows session identified");
                using var probe=new WindowsBridge();
                probe.BindTest(mine);
                async Task Direct(string code,Func<bool> ack){
                    var meta=await mine.TryGetMediaPropertiesAsync();
                    if(meta.AlbumTitle!=marker||meta.Title!=Title||meta.Artist!=Artist)throw new InvalidOperationException("Unexpected player");
                    await probe.ControlAsync(code);
                    await Expect("isolated "+code,ack);
                }
                try{
                    await Expect("isolated seek capability",()=>mine.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled);
                    var demo=new MediaInfo(Title,Artist,false,TimeSpan.FromSeconds(42),TimeSpan.FromSeconds(150),true,true,true,null){
                        CanSeek=true,SourceAppId=mine.SourceAppUserModelId
                    };
                    if(await probe.SeekAsync(demo with{Title="old track"},TimeSpan.FromSeconds(9))||Interlocked.Read(ref repositioned)!=-1)
                        throw new Exception("Stale seek should have been rejected");
                    Console.WriteLine("PASS stale seek rejected before sending");
                    var target=TimeSpan.FromSeconds(112.5);
                    if(!await probe.SeekAsync(demo,target))throw new Exception("Seek rejected");
                    await Expect("real Windows seek received 112.5 seconds",()=>Interlocked.Read(ref repositioned)==target.Ticks);
                    await Direct("next",()=>Volatile.Read(ref received)==1);
                    await Direct("prev",()=>Volatile.Read(ref previous)==1);
                    await Direct("toggle",()=>Volatile.Read(ref started)==1);
                    control.PlaybackStatus=MediaPlaybackStatus.Playing;
                    await Expect("isolated state playing",()=>mine.GetPlaybackInfo().PlaybackStatus==GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
                    await Direct("toggle",()=>Volatile.Read(ref paused)==1);
                }finally{probe.BindTest(null);}
                return;
            }
            control.PlaybackStatus = MediaPlaybackStatus.Playing;
            await Expect("Windows accepted demo session", () => manager.GetSessions().Count == 1);
            using var bridge = new WindowsBridge();
            bridge.MusicChanged += item => current = item;
            var task = bridge.OnlyMusic();
            await Expect("real SMTC metadata", () => current?.Title == Title && current.Artist == Artist && current.Playing);
            await Expect("SMTC timeline", () => current?.Duration.TotalSeconds == 150 && current.Position.TotalSeconds >= 42);
            await Expect("cover decoded on worker", () => current?.Cover?.IsFrozen == true);
            await Expect("enabled actions", () => current != null && current.CanToggle && current.CanNext && current.CanPrevious);
            // Never send media keys. Only target this process's explicitly recognized test session.
            async Task Send(string action)
            {
                if (manager.GetSessions().Count != 1 || current?.Title != Title || current.Artist != Artist)
                    throw new InvalidOperationException("Unexpected media player");
                await bridge.ControlAsync(action);
            }
            await Send("next");
            await Expect("next command delivered", () => Volatile.Read(ref received) == 1);
            await Send("prev");
            await Expect("previous command delivered", () => Volatile.Read(ref previous) == 1);
            await Send("toggle");
            await Expect("pause command delivered", () => Volatile.Read(ref paused) == 1);
            control.PlaybackStatus = MediaPlaybackStatus.Paused;
            await Expect("pause", () => current?.Playing == false);
            await Send("toggle");
            await Expect("play command delivered", () => Volatile.Read(ref started) == 1);
            control.PlaybackStatus = MediaPlaybackStatus.Playing;
            await Expect("play", () => current?.Playing == true);
            control.IsEnabled = false;
            await Expect("session end", () => current == null);
            bridge.Dispose();
            await task;
        }
        finally
        {
            control.IsEnabled = false;
            control.PlaybackStatus = MediaPlaybackStatus.Closed;
            control.DisplayUpdater.ClearAll();
        }
    }
}
