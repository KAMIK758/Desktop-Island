using System.Windows.Media;
using System.Windows.Media.Imaging;
using Windows.Media;
using Windows.Media.Control;
using Windows.Storage.Streams;
using Manager = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionManager;
using Session = Windows.Media.Control.GlobalSystemMediaTransportControlsSession;
using PlayState = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackStatus;
using PlaybackInfo = Windows.Media.Control.GlobalSystemMediaTransportControlsSessionPlaybackInfo;

namespace Island;

internal sealed record MediaInfo(string Title, string Artist, bool Playing,
    TimeSpan Position, TimeSpan Duration, bool CanToggle, bool CanNext,
    bool CanPrevious, ImageSource? Cover)
{
    // Preserve the media application's ID even when only the track position changes.
    public string SourceAppId { get; init; } = "";
    public bool CanSeek { get; init; }
    public double PlaybackRate { get; init; } = 1;
    public double Speed => ValidSpeed(PlaybackRate);
    public static double ValidSpeed(double? value) => value is >0 and <=8 ? value.Value : 1;
}

internal sealed partial class WindowsBridge
{
    readonly SemaphoreSlim _musicWake = new(0, 1);
    volatile Session? _selected;
    int _propertiesChanged;
    MediaInfo? _previousMusic;
    bool _musicInitialized;

    internal bool HasMediaSource(string id)
    {
        try { return !_closed && id.Length != 0 && _selected?.SourceAppUserModelId == id; }
        catch { return false; }
    }

    internal async Task<bool> SeekAsync(MediaInfo track,TimeSpan position)
    {
        var session=_selected;
        if(session==null||_closed||!track.CanSeek||track.Duration<=TimeSpan.Zero||string.IsNullOrEmpty(track.SourceAppId))return false;
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(3));
        try{
            // Confirm the selected session and title at release, never seek the
            // replacement song if a player advanced during a drag.
            var meta=await session.TryGetMediaPropertiesAsync().AsTask(timeout.Token);
            if(!ReferenceEquals(session,_selected)||session.SourceAppUserModelId!=track.SourceAppId||
                meta.Title?.Trim()!=track.Title||(meta.Artist?.Trim()??"")!=track.Artist||
                !session.GetPlaybackInfo().Controls.IsPlaybackPositionEnabled)return false;
            var times=session.GetTimelineProperties();
            if(times.EndTime-times.StartTime!=track.Duration)return false;
            long lower=times.StartTime.Ticks,upper=times.EndTime.Ticks;
            if(times.MaxSeekTime>times.MinSeekTime){
                lower=Math.Max(lower,times.MinSeekTime.Ticks);
                upper=Math.Min(upper,times.MaxSeekTime.Ticks);
            }
            if(upper<=lower)return false;
            long value=Math.Clamp(checked(times.StartTime.Ticks+position.Ticks),lower,upper);
            return await session.TryChangePlaybackPositionAsync(value).AsTask(timeout.Token);
        }catch{return false;}
        finally{Signal(_musicWake);}
    }

    public async Task ControlAsync(string action)
    {
        var session = _selected;
        if (session == null || _closed) return;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token);
        timeout.CancelAfter(TimeSpan.FromSeconds(4));
        bool accepted;
        try
        {
            var info = session.GetPlaybackInfo();
            var c = info.Controls;
            var request = action switch
            {
                "prev" when c.IsPreviousEnabled => session.TrySkipPreviousAsync(),
                "next" when c.IsNextEnabled => session.TrySkipNextAsync(),
                "toggle" when c.IsPlayPauseToggleEnabled => session.TryTogglePlayPauseAsync(),
                "toggle" when info.PlaybackStatus == PlayState.Playing && c.IsPauseEnabled => session.TryPauseAsync(),
                "toggle" when info.PlaybackStatus != PlayState.Playing && c.IsPlayEnabled => session.TryPlayAsync(),
                _ => null
            };
            accepted = request != null && await request.AsTask(timeout.Token);
        }
        catch { accepted = false; }
        if (!accepted && !_closed) Post(() => SystemNotice?.Invoke("播放器暂未响应"));
        // Some players skip MediaPropertiesChanged on a manual track change.
        if (accepted && action is ("prev" or "next")) Interlocked.Exchange(ref _propertiesChanged, 1);
        Signal(_musicWake);
    }

    void ListChanged(Manager sender, SessionsChangedEventArgs args) => Signal(_musicWake);
    void StateChanged(Session sender, PlaybackInfoChangedEventArgs args) => Signal(_musicWake);
    void TrackChanged(Session sender, MediaPropertiesChangedEventArgs args)
    {
        Interlocked.Exchange(ref _propertiesChanged, 1);
        Signal(_musicWake);
    }

    void Select(Session? value)
    {
        var old = _selected;
        if (old != null)
        {
            try { old.PlaybackInfoChanged -= StateChanged; } catch { }
            try { old.MediaPropertiesChanged -= TrackChanged; } catch { }
        }
        _selected = value;
        if (value == null) return;
        try { value.PlaybackInfoChanged += StateChanged; } catch { }
        try { value.MediaPropertiesChanged += TrackChanged; } catch { }
        Interlocked.Exchange(ref _propertiesChanged, 1);
    }

    void Publish(MediaInfo? music)
    {
        if (_musicInitialized && _previousMusic == music) return;
        _musicInitialized = true;
        _previousMusic = music;
        Post(() => MusicChanged?.Invoke(music));
    }

    internal static bool IsQQMusic(string id) =>
        id.Contains("qqmusic", StringComparison.OrdinalIgnoreCase) ||
        id.Contains("qq音乐", StringComparison.OrdinalIgnoreCase);

    internal static int Priority(string id, MediaPlaybackType? type, PlayState state)
    {
        if (state != PlayState.Playing && state != PlayState.Paused) return -1;
        bool qqMusic = IsQQMusic(id);
        if (type == MediaPlaybackType.Video || (!qqMusic && type != MediaPlaybackType.Music)) return -1;
        // A paused player must never obscure a currently playing one.
        return (state == PlayState.Playing ? 2 : 0) + (qqMusic ? 1 : 0);
    }

    static (Session?, PlaybackInfo?) Choose(Manager manager)
    {
        int best = -1;
        (Session?, PlaybackInfo?) result = (null, null);
        foreach (var s in manager.GetSessions())
        {
            try
            {
                var p = s.GetPlaybackInfo();
                int priority = Priority(s.SourceAppUserModelId, p.PlaybackType, p.PlaybackStatus);
                if (priority <= best) continue;
                best = priority;
                result = (s, p);
            }
            catch { } // A session that is closing should not hide other sources.
        }
        return result;
    }

    async Task MusicLoop(CancellationToken token)
    {
        while (!token.IsCancellationRequested)
        {
            Manager? manager = null;
            try
            {
                manager = await Manager.RequestAsync().AsTask(token);
                try { manager.SessionsChanged += ListChanged; } catch { }
                string title = "", artist = "", album = "", source = "";
                long nextCheck = 0;
                ImageSource? cover = null;
                while (!token.IsCancellationRequested)
                {
                    var (session, playback) = Choose(manager);
                    if (session == null || playback == null)
                    {
                        if (_selected != null) Select(null);
                        source = title = artist = album = "";
                        cover = null;
                        Publish(null);
                        await _musicWake.WaitAsync(2400, token);
                        continue;
                    }

                    var id = session.SourceAppUserModelId;
                    if (!ReferenceEquals(_selected, session)) Select(session);
                    bool refresh = Interlocked.Exchange(ref _propertiesChanged, 0) != 0;
                    bool playing = playback.PlaybackStatus == PlayState.Playing;
                    if (source != id)
                    {
                        source = id;
                        title = artist = album = "";
                        cover = null;
                        refresh = true;
                    }
                    if (refresh || Environment.TickCount64 >= nextCheck)
                    {
                        nextCheck = Environment.TickCount64 + (playing ? 5000 : 12000);
                        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                        timeout.CancelAfter(2500);
                        try
                        {
                            var meta = await session.TryGetMediaPropertiesAsync().AsTask(timeout.Token);
                            var track = meta.Title?.Trim() ?? "";
                            var by = meta.Artist?.Trim() ?? "";
                            var record = meta.AlbumTitle?.Trim() ?? "";
                            if (track != title || by != artist || record != album) cover = null;
                            title = track; artist = by; album = record;
                            if (cover == null && meta.Thumbnail != null)
                                cover = await ReadCover(meta.Thumbnail, timeout.Token);
                        }
                        catch { } // Control and timing still work without metadata.
                    }

                    var speed = MediaInfo.ValidSpeed(playback.PlaybackRate);
                    var (position, duration) = Timing(session, playing, speed);
                    var controls = playback.Controls;
                    var toggle = controls.IsPlayPauseToggleEnabled ||
                        (playing ? controls.IsPauseEnabled : controls.IsPlayEnabled);
                    var fallback = IsQQMusic(id) ? "QQ 音乐" : "音乐";
                    Publish(new MediaInfo(title.Length == 0 ? fallback : title,
                        artist, playing, position, duration, toggle,
                        controls.IsNextEnabled, controls.IsPreviousEnabled, cover) { SourceAppId = id, PlaybackRate = speed, CanSeek = controls.IsPlaybackPositionEnabled && duration>TimeSpan.Zero && title.Length>0 });

                    // Timeline refresh is only needed for a playing session. An event
                    // from the player or a control button wakes this loop sooner.
                    await _musicWake.WaitAsync(playing ? 850 : 1800, token);
                }
            }
            catch (OperationCanceledException) when (token.IsCancellationRequested) { break; }
            catch { Publish(null); }
            finally
            {
                Select(null);
                if (manager != null)
                    try { manager.SessionsChanged -= ListChanged; } catch { }
            }
            try { await Task.Delay(6000, token); } catch (OperationCanceledException) { break; }
        }
    }

    static (TimeSpan Position, TimeSpan Duration) Timing(Session session, bool playing, double rate)
    {
        try
        {
            var t = session.GetTimelineProperties();
            var duration = t.EndTime - t.StartTime;
            if (duration <= TimeSpan.Zero) return default;
            var position = (t.Position - t.StartTime).TotalSeconds;
            var age = DateTimeOffset.UtcNow - t.LastUpdatedTime;
            // SMTC may update the timeline only on seeks or play/pause. Never advance
            // streams without a duration or based on a missing origin timestamp.
            if (playing && age > TimeSpan.Zero && age.TotalSeconds < duration.TotalSeconds / rate + 1)
                position += age.TotalSeconds * rate;
            // Round only the displayed timestamp. Quantizing the source here
            // makes the position jump backwards between sub-second reports.
            return (TimeSpan.FromSeconds(Math.Clamp(position, 0, duration.TotalSeconds)), duration);
        }
        catch { return default; }
    }

    static async Task<ImageSource?> ReadCover(IRandomAccessStreamReference image, CancellationToken token, int width = 160)
    {
        try
        {
            using var stream = await image.OpenReadAsync().AsTask(token);
            if (stream.Size is 0 or > 8 * 1024 * 1024) return null;
            using var reader = new DataReader(stream.GetInputStreamAt(0));
            var length = await reader.LoadAsync((uint)stream.Size).AsTask(token);
            if (length == 0) return null;
            byte[] bytes = new byte[length];
            reader.ReadBytes(bytes);
            using var memory = new MemoryStream(bytes, false);
            var cover = new BitmapImage();
            cover.BeginInit();
            cover.CacheOption = BitmapCacheOption.OnLoad;
            cover.DecodePixelWidth = width;
            cover.StreamSource = memory;
            cover.EndInit();
            cover.Freeze();
            return cover;
        }
        catch { return null; }
    }
}
