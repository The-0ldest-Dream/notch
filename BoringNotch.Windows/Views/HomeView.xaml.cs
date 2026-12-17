using System;
using System.Windows;
using System.Windows.Animation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using WinMedia = Windows.Media;

namespace BoringNotch;

public partial class HomeView : UserControl
{
    private MediaService _media = null!;
    private AppSettings _settings = null!;
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private bool _seeking;
    private double _seekFraction;
    private bool _active;
    private bool _wasPlaying;

    private static readonly Brush Dim = new SolidColorBrush(Color.FromArgb(0x99, 255, 255, 255));

    public HomeView()
    {
        InitializeComponent();
        _timer.Tick += (_, _) => UpdateProgress();
    }

    public void Init(MediaService media, AppSettings settings)
    {
        _media = media;
        _settings = settings;
        _media.Changed += Refresh;
        _settings.PropertyChanged += (_, _) => Refresh();
        Refresh();
    }

    /// <summary>The progress timer only runs while this tab is actually on screen.</summary>
    public void SetActive(bool active)
    {
        _active = active;
        if (active) { Refresh(); _timer.Start(); }
        else _timer.Stop();
    }

    // ---------------------------------------------------------------- rendering
    private void Refresh()
    {
        if (_media == null) return;

        bool has = _media.HasSession && !string.IsNullOrWhiteSpace(_media.Title);
        TitleText.Text = has ? _media.Title : "Nothing playing";
        ArtistText.Text = has
            ? (string.IsNullOrWhiteSpace(_media.Artist) ? _media.Album : _media.Artist)
            : "Start playback in any media app";

        // Album art + glow
        if (_media.AlbumArt != null)
        {
            var brush = new ImageBrush(_media.AlbumArt) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            ArtBorder.Background = brush;
            GlowBorder.Background = brush;
            ArtPlaceholder.Visibility = Visibility.Collapsed;
        }
        else
        {
            ArtBorder.Background = new SolidColorBrush(Color.FromRgb(0x1C, 0x1C, 0x1E));
            GlowBorder.Background = Brushes.Transparent;
            ArtPlaceholder.Visibility = Visibility.Visible;
        }

        bool playing = _media.IsPlaying;
        PlayBtn.Content = playing ? "\uE769" : "\uE768";

        // Same feel as the macOS view: art shrinks and dims while paused.
        if (playing != _wasPlaying || !_active)
        {
            _wasPlaying = playing;
            var dur = TimeSpan.FromMilliseconds(250);
            var scale = new DoubleAnimation(playing ? 1.0 : 0.88, dur) { EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut } };
            ArtScale.BeginAnimation(ScaleTransform.ScaleXProperty, scale);
            ArtScale.BeginAnimation(ScaleTransform.ScaleYProperty, scale);
            PausedDim.BeginAnimation(OpacityProperty, new DoubleAnimation(playing ? 0 : 0.55, dur));
        }

        bool glow = _settings.LightingEffect && _media.AlbumArt != null;
        GlowBorder.Visibility = glow ? Visibility.Visible : Visibility.Collapsed;
        GlowBorder.BeginAnimation(OpacityProperty, new DoubleAnimation(playing && glow ? 0.55 : 0, TimeSpan.FromMilliseconds(300)));

        // Visualizer
        Viz.Visibility = _settings.UseMusicVisualizer ? Visibility.Visible : Visibility.Collapsed;
        Viz.IsActive = playing && _settings.UseMusicVisualizer;
        Viz.BarColor = _settings.ColoredSpectrogram ? _media.AccentColor : Colors.White;

        // Seek bar tint follows the artwork when the visualizer is coloured
        SeekFill.Background = new SolidColorBrush(_settings.ColoredSpectrogram ? _media.AccentColor : Colors.White);

        // Buttons
        PrevBtn.IsEnabled = _media.HasSession && _media.CanPrevious;
        NextBtn.IsEnabled = _media.HasSession && _media.CanNext;
        PlayBtn.IsEnabled = _media.HasSession;

        var sr = _settings.ShowShuffleAndRepeat ? Visibility.Visible : Visibility.Collapsed;
        ShuffleBtn.Visibility = sr;
        RepeatBtn.Visibility = sr;
        ShuffleBtn.Foreground = (_media.IsShuffle ?? false) ? new SolidColorBrush(_media.AccentColor) : Dim;
        var rep = _media.Repeat ?? WinMedia.MediaPlaybackAutoRepeatMode.None;
        RepeatBtn.Content = rep == WinMedia.MediaPlaybackAutoRepeatMode.Track ? "\uE8ED" : "\uE8EE";
        RepeatBtn.Foreground = rep != WinMedia.MediaPlaybackAutoRepeatMode.None ? new SolidColorBrush(_media.AccentColor) : Dim;

        UpdateProgress();
    }

    private void UpdateProgress()
    {
        if (_media == null || _seeking) return;

        var dur = _media.Duration;
        bool hasTimeline = dur > TimeSpan.Zero && _media.HasSession;
        var pos = _media.GetElapsed();

        SeekHit.Opacity = hasTimeline ? 1.0 : 0.35;
        SeekHit.IsHitTestVisible = hasTimeline && _media.CanSeek;

        double f = hasTimeline ? Math.Clamp(pos.TotalSeconds / dur.TotalSeconds, 0, 1) : 0;
        SetFill(f);
        ElapsedText.Text = hasTimeline ? Format(pos) : "";
        RemainingText.Text = hasTimeline ? "-" + Format(dur - pos) : "";
    }

    private void SetFill(double fraction)
    {
        SeekFill.Width = Math.Max(0, fraction * SeekTrack.ActualWidth);
    }

    private static string Format(TimeSpan t)
    {
        if (t < TimeSpan.Zero) t = TimeSpan.Zero;
        return t.TotalHours >= 1
            ? $"{(int)t.TotalHours}:{t.Minutes:00}:{t.Seconds:00}"
            : $"{(int)t.TotalMinutes}:{t.Seconds:00}";
    }

    // ------------------------------------------------------------------ events
    private void SeekTrack_SizeChanged(object sender, SizeChangedEventArgs e) => UpdateProgress();

    private void Seek_Down(object sender, MouseButtonEventArgs e)
    {
        if (!_media.CanSeek || _media.Duration <= TimeSpan.Zero) return;
        _seeking = true;
        SeekHit.CaptureMouse();
        UpdateSeek(e.GetPosition(SeekTrack).X);
        e.Handled = true;
    }

    private void Seek_Move(object sender, MouseEventArgs e)
    {
        if (_seeking) UpdateSeek(e.GetPosition(SeekTrack).X);
    }

    private void Seek_Up(object sender, MouseButtonEventArgs e)
    {
        if (!_seeking) return;
        _seeking = false;
        SeekHit.ReleaseMouseCapture();
        _ = _media.SeekAsync(_seekFraction);
        e.Handled = true;
    }

    private void UpdateSeek(double x)
    {
        double w = Math.Max(1, SeekTrack.ActualWidth);
        _seekFraction = Math.Clamp(x / w, 0, 1);
        SetFill(_seekFraction);
        ElapsedText.Text = Format(TimeSpan.FromSeconds(_seekFraction * _media.Duration.TotalSeconds));
    }

    private async void Play_Click(object sender, RoutedEventArgs e) => await _media.TogglePlayPauseAsync();
    private async void Next_Click(object sender, RoutedEventArgs e) => await _media.NextAsync();
    private async void Prev_Click(object sender, RoutedEventArgs e) => await _media.PreviousAsync();
    private async void Shuffle_Click(object sender, RoutedEventArgs e) => await _media.ToggleShuffleAsync();
    private async void Repeat_Click(object sender, RoutedEventArgs e) => await _media.CycleRepeatAsync();
    private void Art_Click(object sender, MouseButtonEventArgs e) => _media.OpenSourceApp();
}
