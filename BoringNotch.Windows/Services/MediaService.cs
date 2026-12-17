using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Windows.Media.Control;
using WinMedia = Windows.Media;

namespace BoringNotch;

/// <summary>
/// Now-playing information and transport controls for whatever app is playing media
/// (Spotify, Apple Music, YouTube Music in a browser, VLC, ...), via the Windows
/// System Media Transport Controls (GSMTC). This replaces the macOS
/// NowPlaying / AppleMusic / Spotify / YouTubeMusic controllers.
/// All members must be used from the UI thread.
/// </summary>
public sealed class MediaService
{
    private readonly Dispatcher _ui = Application.Current.Dispatcher;
    private GlobalSystemMediaTransportControlsSessionManager? _manager;
    private GlobalSystemMediaTransportControlsSession? _session;
    private readonly List<GlobalSystemMediaTransportControlsSession> _subscribed = new();
    private int _refreshVersion;

    // timeline
    private TimeSpan _start, _end, _position;
    private DateTimeOffset _lastUpdated = DateTimeOffset.Now;
    private double _rate = 1.0;

    public event Action? Changed;
    public event Action? TrackChanged;

    public bool HasSession => _session != null;
    public string Title { get; private set; } = "";
    public string Artist { get; private set; } = "";
    public string Album { get; private set; } = "";
    public bool IsPlaying { get; private set; }
    public BitmapSource? AlbumArt { get; private set; }
    public Color AccentColor { get; private set; } = Colors.White;
    public string? SourceAppId { get; private set; }

    public bool CanPrevious { get; private set; }
    public bool CanNext { get; private set; }
    public bool CanSeek { get; private set; }
    public bool? IsShuffle { get; private set; }
    public WinMedia.MediaPlaybackAutoRepeatMode? Repeat { get; private set; }

    public TimeSpan Duration => _end > _start ? _end - _start : TimeSpan.Zero;

    // ------------------------------------------------------------------ setup
    public async Task InitializeAsync()
    {
        try
        {
            _manager = await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
            _manager.CurrentSessionChanged += (_, _) => _ui.InvokeAsync(Reselect);
            _manager.SessionsChanged += (_, _) => _ui.InvokeAsync(() => { SubscribeAll(); Reselect(); });
            SubscribeAll();
            Reselect();
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Media service init");
        }
    }

    private void SubscribeAll()
    {
        if (_manager == null) return;
        foreach (var s in _subscribed)
        {
            s.PlaybackInfoChanged -= OnPlaybackInfoChanged;
            s.MediaPropertiesChanged -= OnMediaPropertiesChanged;
            s.TimelinePropertiesChanged -= OnTimelinePropertiesChanged;
        }
        _subscribed.Clear();

        foreach (var s in _manager.GetSessions())
        {
            s.PlaybackInfoChanged += OnPlaybackInfoChanged;
            s.MediaPropertiesChanged += OnMediaPropertiesChanged;
            s.TimelinePropertiesChanged += OnTimelinePropertiesChanged;
            _subscribed.Add(s);
        }
    }

    private void OnPlaybackInfoChanged(GlobalSystemMediaTransportControlsSession s, PlaybackInfoChangedEventArgs a) =>
        _ui.InvokeAsync(() =>
        {
            // Another app may have started playing: re-evaluate which session to show.
            var best = PickSession();
            if (!ReferenceEquals(best, _session)) Reselect();
            else { RefreshPlayback(); RefreshTimeline(); Changed?.Invoke(); }
        });

    private void OnMediaPropertiesChanged(GlobalSystemMediaTransportControlsSession s, MediaPropertiesChangedEventArgs a) =>
        _ui.InvokeAsync(async () =>
        {
            if (ReferenceEquals(s, _session)) await RefreshMediaAsync();
        });

    private void OnTimelinePropertiesChanged(GlobalSystemMediaTransportControlsSession s, TimelinePropertiesChangedEventArgs a) =>
        _ui.InvokeAsync(() =>
        {
            if (!ReferenceEquals(s, _session)) return;
            RefreshTimeline();
            Changed?.Invoke();
        });

    private GlobalSystemMediaTransportControlsSession? PickSession()
    {
        if (_manager == null) return null;
        try
        {
            var current = _manager.GetCurrentSession();
            if (current != null && IsSessionPlaying(current)) return current;
            foreach (var s in _manager.GetSessions())
                if (IsSessionPlaying(s)) return s;
            return current ?? _manager.GetSessions().FirstOrDefault();
        }
        catch
        {
            return null;
        }
    }

    private static bool IsSessionPlaying(GlobalSystemMediaTransportControlsSession s)
    {
        try { return s.GetPlaybackInfo().PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing; }
        catch { return false; }
    }

    private async void Reselect()
    {
        _session = PickSession();
        if (_session == null)
        {
            Title = Artist = Album = "";
            AlbumArt = null;
            AccentColor = Colors.White;
            IsPlaying = false;
            SourceAppId = null;
            CanPrevious = CanNext = CanSeek = false;
            _start = _end = _position = TimeSpan.Zero;
            Changed?.Invoke();
            return;
        }

        SourceAppId = _session.SourceAppUserModelId;
        RefreshPlayback();
        RefreshTimeline();
        await RefreshMediaAsync();
    }

    // --------------------------------------------------------------- refreshing
    private async Task RefreshMediaAsync()
    {
        var session = _session;
        if (session == null) return;
        int version = ++_refreshVersion;

        try
        {
            var props = await session.TryGetMediaPropertiesAsync();
            if (version != _refreshVersion || !ReferenceEquals(session, _session)) return;

            string title = props.Title ?? "";
            string artist = props.Artist ?? "";
            string album = props.AlbumTitle ?? "";

            BitmapSource? art = null;
            if (props.Thumbnail != null)
            {
                try
                {
                    using var ras = await props.Thumbnail.OpenReadAsync();
                    using var ms = new MemoryStream();
                    using (var input = ras.AsStreamForRead())
                        await input.CopyToAsync(ms);

                    if (ms.Length > 0)
                    {
                        ms.Position = 0;
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.StreamSource = ms;
                        bmp.EndInit();
                        bmp.Freeze();
                        art = bmp;
                    }
                }
                catch (Exception ex)
                {
                    Logger.Log(ex, "Reading thumbnail");
                }
            }

            if (version != _refreshVersion || !ReferenceEquals(session, _session)) return;

            bool trackChanged = title != Title || artist != Artist;
            Title = title;
            Artist = artist;
            Album = album;
            AlbumArt = art;
            AccentColor = ColorUtil.Accent(art);

            Changed?.Invoke();
            if (trackChanged && !string.IsNullOrEmpty(title)) TrackChanged?.Invoke();
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Reading media properties");
        }
    }

    private void RefreshPlayback()
    {
        try
        {
            var info = _session?.GetPlaybackInfo();
            if (info == null) { IsPlaying = false; return; }

            IsPlaying = info.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;
            var c = info.Controls;
            CanPrevious = c.IsPreviousEnabled;
            CanNext = c.IsNextEnabled;
            CanSeek = c.IsPlaybackPositionEnabled;
            IsShuffle = info.IsShuffleActive;
            Repeat = info.AutoRepeatMode;
            _rate = info.PlaybackRate ?? 1.0;
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Reading playback info");
        }
    }

    private void RefreshTimeline()
    {
        try
        {
            var t = _session?.GetTimelineProperties();
            if (t == null) { _start = _end = _position = TimeSpan.Zero; return; }
            _start = t.StartTime;
            _end = t.EndTime;
            _position = t.Position;
            _lastUpdated = t.LastUpdatedTime;
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Reading timeline");
        }
    }

    /// <summary>Elapsed time, extrapolated while playing so the progress bar moves smoothly.</summary>
    public TimeSpan GetElapsed()
    {
        var pos = _position;
        if (IsPlaying)
        {
            var delta = DateTimeOffset.Now - _lastUpdated;
            if (delta > TimeSpan.Zero && delta < TimeSpan.FromHours(6))
                pos += TimeSpan.FromSeconds(delta.TotalSeconds * _rate);
        }
        var elapsed = pos - _start;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        var dur = Duration;
        if (dur > TimeSpan.Zero && elapsed > dur) elapsed = dur;
        return elapsed;
    }

    // ----------------------------------------------------------------- commands
    public async Task TogglePlayPauseAsync()
    {
        try { if (_session != null) await _session.TryTogglePlayPauseAsync(); }
        catch (Exception ex) { Logger.Log(ex, "Play/pause"); }
    }

    public async Task NextAsync()
    {
        try { if (_session != null) await _session.TrySkipNextAsync(); }
        catch (Exception ex) { Logger.Log(ex, "Next"); }
    }

    public async Task PreviousAsync()
    {
        try { if (_session != null) await _session.TrySkipPreviousAsync(); }
        catch (Exception ex) { Logger.Log(ex, "Previous"); }
    }

    public async Task SeekAsync(double fraction)
    {
        try
        {
            if (_session == null || Duration <= TimeSpan.Zero) return;
            var target = _start + TimeSpan.FromSeconds(Math.Clamp(fraction, 0, 1) * Duration.TotalSeconds);

            // optimistic update so the bar doesn't jump back while the app catches up
            _position = target;
            _lastUpdated = DateTimeOffset.Now;

            await _session.TryChangePlaybackPositionAsync(target.Ticks);
        }
        catch (Exception ex) { Logger.Log(ex, "Seek"); }
    }

    public async Task ToggleShuffleAsync()
    {
        try { if (_session != null) await _session.TryChangeShuffleActiveAsync(!(IsShuffle ?? false)); }
        catch (Exception ex) { Logger.Log(ex, "Shuffle"); }
    }

    public async Task CycleRepeatAsync()
    {
        try
        {
            if (_session == null) return;
            var next = (Repeat ?? WinMedia.MediaPlaybackAutoRepeatMode.None) switch
            {
                WinMedia.MediaPlaybackAutoRepeatMode.None => WinMedia.MediaPlaybackAutoRepeatMode.List,
                WinMedia.MediaPlaybackAutoRepeatMode.List => WinMedia.MediaPlaybackAutoRepeatMode.Track,
                _ => WinMedia.MediaPlaybackAutoRepeatMode.None,
            };
            await _session.TryChangeAutoRepeatModeAsync(next);
        }
        catch (Exception ex) { Logger.Log(ex, "Repeat"); }
    }

    /// <summary>Bring the playing app to the front (the macOS app does this when you click the album art).</summary>
    public void OpenSourceApp()
    {
        try
        {
            var id = SourceAppId;
            if (string.IsNullOrWhiteSpace(id)) return;

            if (id.Contains('!'))
            {
                // Packaged (Store) app: launch/activate by AppUserModelId.
                Process.Start(new ProcessStartInfo("explorer.exe", $"shell:AppsFolder\\{id}") { UseShellExecute = true });
                return;
            }

            var name = Path.GetFileNameWithoutExtension(id);
            var proc = Process.GetProcessesByName(name).FirstOrDefault(p => p.MainWindowHandle != IntPtr.Zero);
            if (proc != null) Native.NativeMethods.SetForegroundWindow(proc.MainWindowHandle);
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Open source app");
        }
    }
}
