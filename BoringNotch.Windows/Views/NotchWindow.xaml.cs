using System;
using System.Windows;
using System.Windows.Animation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using BoringNotch.Native;
using Microsoft.Win32;

namespace BoringNotch;

public enum NotchTab { Home, Shelf, Calendar }

internal enum SneakKind { None, Track, Battery, Volume }

/// <summary>
/// The notch overlay: a borderless, transparent, always-on-top, non-activating window pinned to the
/// top-centre of the primary display. Port of ContentView.swift / BoringViewModel.swift.
/// </summary>
public partial class NotchWindow : Window
{
    private const double OpenW = 640;
    private const double OpenH = 190;

    private readonly AppSettings _s;
    private readonly MediaService _media;
    private readonly BatteryService _battery;
    private readonly VolumeService _volume;
    private readonly ShelfService _shelf;
    private readonly FullscreenDetector _fs;

    private readonly DispatcherTimer _hoverTimer = new();
    private readonly DispatcherTimer _closeTimer = new() { Interval = TimeSpan.FromMilliseconds(250) };
    private readonly DispatcherTimer _sneakTimer = new();
    private readonly DispatcherTimer _topmostTimer = new() { Interval = TimeSpan.FromSeconds(2) };

    private bool _open;
    private bool _hovering;
    private bool _dragActive;
    private bool _hiddenByFullscreen;
    private SneakKind _sneak = SneakKind.None;
    private NotchTab _tab = NotchTab.Home;
    private bool _initialised;

    private IntPtr _hwnd;

    internal NotchWindow(AppSettings settings, MediaService media, BatteryService battery,
                         VolumeService volume, ShelfService shelf, FullscreenDetector fullscreen)
    {
        InitializeComponent();

        _s = settings;
        _media = media;
        _battery = battery;
        _volume = volume;
        _shelf = shelf;
        _fs = fullscreen;

        HomeView.Init(_media, _s);
        ShelfView.Init(_shelf, _s);

        // hover / close behaviour
        _hoverTimer.Tick += (_, _) =>
        {
            _hoverTimer.Stop();
            if (_hovering && !_open) Open();
        };
        _closeTimer.Tick += (_, _) =>
        {
            _closeTimer.Stop();
            if (!_hovering && !_dragActive && !ShelfView.IsDragging) CloseNotch();
        };
        _sneakTimer.Tick += (_, _) =>
        {
            _sneakTimer.Stop();
            _sneak = SneakKind.None;
            ApplyState(true);
        };
        _topmostTimer.Tick += (_, _) => AssertTopmost();

        Pill.MouseEnter += (_, _) =>
        {
            _hovering = true;
            _closeTimer.Stop();
            if (!_open && _s.OpenOnHover)
            {
                _hoverTimer.Interval = TimeSpan.FromSeconds(Math.Max(0.01, _s.MinimumHoverDuration));
                _hoverTimer.Stop();
                _hoverTimer.Start();
            }
        };
        Pill.MouseLeave += (_, _) =>
        {
            _hovering = false;
            _hoverTimer.Stop();
            if (_open) { _closeTimer.Stop(); _closeTimer.Start(); }
        };
        Pill.MouseLeftButtonUp += (_, _) => { if (!_open) Open(); };
        Pill.PreviewMouseWheel += Pill_PreviewMouseWheel;

        // dropping files on the notch -> shelf
        Pill.DragEnter += Pill_DragEnter;
        Pill.DragOver += Pill_DragOver;
        Pill.DragLeave += Pill_DragLeave;
        Pill.Drop += Pill_Drop;

        // model events
        _media.Changed += () => { UpdateMini(); ApplyState(true); };
        _media.TrackChanged += OnTrackChanged;
        _battery.Changed += UpdateBattery;
        _battery.PowerSourceChanged += OnPowerSourceChanged;
        _volume.Changed += OnVolumeChanged;
        _fs.Changed += UpdateHidden;
        _s.PropertyChanged += (_, _) => RefreshAll();

        SystemEvents.DisplaySettingsChanged += OnDisplaySettingsChanged;
        Closed += (_, _) => SystemEvents.DisplaySettingsChanged -= OnDisplaySettingsChanged;

        PositionWindow();
        UpdateBattery();
        UpdateMini();
        SelectTab(NotchTab.Home);
        RefreshAll();
        _initialised = true;
        ApplyState(false);
    }

    // ============================================================= window setup
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _hwnd = new WindowInteropHelper(this).Handle;

        // Tool window: no taskbar button, not in Alt+Tab. No-activate: clicking it never steals focus.
        int ex = NativeMethods.GetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE);
        NativeMethods.SetWindowLong(_hwnd, NativeMethods.GWL_EXSTYLE,
            ex | NativeMethods.WS_EX_TOOLWINDOW | NativeMethods.WS_EX_NOACTIVATE);

        HwndSource.FromHwnd(_hwnd)?.AddHook(WndProc);
        ApplyCaptureAffinity();
        _topmostTimer.Start();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_MOUSEACTIVATE)
        {
            handled = true;
            return new IntPtr(NativeMethods.MA_NOACTIVATE);
        }
        return IntPtr.Zero;
    }

    private void AssertTopmost()
    {
        if (_hwnd == IntPtr.Zero || _hiddenByFullscreen) return;
        NativeMethods.SetWindowPos(_hwnd, NativeMethods.HWND_TOPMOST, 0, 0, 0, 0,
            NativeMethods.SWP_NOMOVE | NativeMethods.SWP_NOSIZE | NativeMethods.SWP_NOACTIVATE);
    }

    private void ApplyCaptureAffinity()
    {
        if (_hwnd == IntPtr.Zero) return;
        try
        {
            NativeMethods.SetWindowDisplayAffinity(_hwnd,
                _s.HideFromScreenRecording ? NativeMethods.WDA_EXCLUDEFROMCAPTURE : NativeMethods.WDA_NONE);
        }
        catch { /* older Windows builds */ }
    }

    private void OnDisplaySettingsChanged(object? sender, EventArgs e) =>
        Dispatcher.InvokeAsync(PositionWindow);

    private void PositionWindow()
    {
        Left = (SystemParameters.PrimaryScreenWidth - Width) / 2;
        Top = 0;
    }

    // ================================================================== state
    private void RefreshAll()
    {
        if (_initialised)
        {
            ApplyCaptureAffinity();
        }
        _volume.Enabled = _s.HudReplacement;
        UpdateShadow();
        UpdateBattery();
        UpdateMini();
        UpdateHidden();
        SelectTab(_tab);
        if (_initialised) ApplyState(true);
    }

    private void UpdateShadow()
    {
        if (_s.EnableShadow)
        {
            Bg.Effect ??= new DropShadowEffect
            {
                Color = Colors.Black,
                BlurRadius = 18,
                ShadowDepth = 0,
                Opacity = 0.55,
            };
        }
        else
        {
            Bg.Effect = null;
        }
    }

    private void UpdateHidden()
    {
        bool hide = _fs.IsFullscreen &&
                    (_s.HideInFullscreen == HideNotchOption.Always ||
                     (_s.HideInFullscreen == HideNotchOption.NowPlayingOnly && _media.IsPlaying));

        if (hide == _hiddenByFullscreen) return;
        _hiddenByFullscreen = hide;

        if (hide)
        {
            _open = false;
            Visibility = Visibility.Hidden;
        }
        else
        {
            Visibility = Visibility.Visible;
            AssertTopmost();
            ApplyState(false);
        }
    }

    private Size ComputeSize(bool live)
    {
        if (_open) return new Size(OpenW, OpenH);

        double w = _s.ClosedWidth;
        double h = _s.ClosedHeight;

        // room for the album art (left) and the visualizer (right)
        if (live) w += 2 * (h - 6);

        switch (_sneak)
        {
            case SneakKind.Track: w = Math.Max(w, 420); break;
            case SneakKind.Battery: w = Math.Max(w, 300); break;
            case SneakKind.Volume: w = Math.Max(w, 330); break;
        }
        return new Size(w, h);
    }

    private void ApplyState(bool animate)
    {
        bool live = _media.HasSession && _media.IsPlaying;
        var size = ComputeSize(live);

        double top = _open ? (_s.CornerRadiusScaling ? 19 : 6) : 6;
        double bottom = _open ? (_s.CornerRadiusScaling ? 24 : 14) : 14;

        // closed-state content
        bool showClosed = !_open;
        MiniArt.Visibility = showClosed && live && _media.AlbumArt != null ? Visibility.Visible : Visibility.Collapsed;
        MiniViz.Visibility = showClosed && live && _s.UseMusicVisualizer ? Visibility.Visible : Visibility.Collapsed;
        MiniViz.IsActive = live;
        MiniViz.BarColor = _s.ColoredSpectrogram ? _media.AccentColor : Colors.White;

        SneakTrackText.Visibility = showClosed && _sneak == SneakKind.Track ? Visibility.Visible : Visibility.Collapsed;
        SneakBattery.Visibility = showClosed && _sneak == SneakKind.Battery ? Visibility.Visible : Visibility.Collapsed;
        SneakVolume.Visibility = showClosed && _sneak == SneakKind.Volume ? Visibility.Visible : Visibility.Collapsed;

        OpenLayer.IsHitTestVisible = _open;
        HomeView.SetActive(_open && _tab == NotchTab.Home);

        if (!animate || !IsLoaded)
        {
            Pill.BeginAnimation(WidthProperty, null);
            Pill.BeginAnimation(HeightProperty, null);
            Bg.BeginAnimation(NotchBackground.TopRadiusProperty, null);
            Bg.BeginAnimation(NotchBackground.BottomRadiusProperty, null);
            ClosedLayer.BeginAnimation(OpacityProperty, null);
            OpenLayer.BeginAnimation(OpacityProperty, null);

            Pill.Width = size.Width;
            Pill.Height = size.Height;
            Bg.TopRadius = top;
            Bg.BottomRadius = bottom;
            ClosedLayer.Opacity = _open ? 0 : 1;
            OpenLayer.Opacity = _open ? 1 : 0;
            return;
        }

        bool opening = _open;
        var dur = TimeSpan.FromMilliseconds(opening ? 420 : 280);
        IEasingFunction ease = opening
            ? new BackEase { EasingMode = EasingMode.EaseOut, Amplitude = 0.35 }
            : new CubicEase { EasingMode = EasingMode.EaseInOut };

        Pill.BeginAnimation(WidthProperty, new DoubleAnimation(size.Width, dur) { EasingFunction = ease });
        Pill.BeginAnimation(HeightProperty, new DoubleAnimation(size.Height, dur) { EasingFunction = ease });
        Bg.BeginAnimation(NotchBackground.TopRadiusProperty, new DoubleAnimation(top, dur) { EasingFunction = ease });
        Bg.BeginAnimation(NotchBackground.BottomRadiusProperty, new DoubleAnimation(bottom, dur) { EasingFunction = ease });

        ClosedLayer.BeginAnimation(OpacityProperty,
            new DoubleAnimation(_open ? 0 : 1, TimeSpan.FromMilliseconds(_open ? 120 : 220))
            { BeginTime = _open ? TimeSpan.Zero : TimeSpan.FromMilliseconds(120) });
        OpenLayer.BeginAnimation(OpacityProperty,
            new DoubleAnimation(_open ? 1 : 0, TimeSpan.FromMilliseconds(_open ? 240 : 110))
            { BeginTime = _open ? TimeSpan.FromMilliseconds(110) : TimeSpan.Zero });
    }

    private void Open(NotchTab? tab = null)
    {
        _hoverTimer.Stop();
        _sneakTimer.Stop();
        _sneak = SneakKind.None;

        if (tab.HasValue) SelectTab(tab.Value);
        else SelectTab(_tab);

        if (_open) { ApplyState(true); return; }
        _open = true;
        ApplyState(true);
    }

    private void CloseNotch()
    {
        if (!_open) return;
        _open = false;
        ApplyState(true);
    }

    // ==================================================================== tabs
    private void SelectTab(NotchTab tab)
    {
        if (tab == NotchTab.Shelf && !_s.BoringShelf) tab = NotchTab.Home;
        if (tab == NotchTab.Calendar && !_s.ShowCalendar) tab = NotchTab.Home;
        _tab = tab;

        HomeView.Visibility = tab == NotchTab.Home ? Visibility.Visible : Visibility.Collapsed;
        ShelfView.Visibility = tab == NotchTab.Shelf ? Visibility.Visible : Visibility.Collapsed;
        CalendarView.Visibility = tab == NotchTab.Calendar ? Visibility.Visible : Visibility.Collapsed;

        TabShelf.Visibility = _s.BoringShelf ? Visibility.Visible : Visibility.Collapsed;
        TabCalendar.Visibility = _s.ShowCalendar ? Visibility.Visible : Visibility.Collapsed;

        var active = Brushes.White;
        var dim = new SolidColorBrush(Color.FromArgb(0x80, 255, 255, 255));
        TabHome.Foreground = tab == NotchTab.Home ? active : dim;
        TabShelf.Foreground = tab == NotchTab.Shelf ? active : dim;
        TabCalendar.Foreground = tab == NotchTab.Calendar ? active : dim;

        HomeView.SetActive(_open && tab == NotchTab.Home);
    }

    private void Tab_Click(object sender, RoutedEventArgs e)
    {
        if (sender is Button b && b.Tag is string name && Enum.TryParse<NotchTab>(name, out var tab))
            SelectTab(tab);
    }

    private void Settings_Click(object sender, RoutedEventArgs e)
    {
        CloseNotch();
        App.Current.ShowSettings();
    }

    // ================================================================ gestures
    private void Pill_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (!_s.EnableGestures) return;
        if (!_open && e.Delta < 0) { Open(); e.Handled = true; }          // swipe down -> open
        else if (_open && e.Delta > 0 && _tab != NotchTab.Shelf) { CloseNotch(); e.Handled = true; } // swipe up -> close
    }

    // ============================================================= drag & drop
    private void Pill_DragEnter(object sender, DragEventArgs e)
    {
        if (!_s.BoringShelf || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
        _dragActive = true;
        _closeTimer.Stop();
        Open(NotchTab.Shelf);
        e.Effects = DragDropEffects.Copy;
        e.Handled = true;
    }

    private void Pill_DragOver(object sender, DragEventArgs e)
    {
        e.Effects = _s.BoringShelf && e.Data.GetDataPresent(DataFormats.FileDrop)
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void Pill_DragLeave(object sender, DragEventArgs e)
    {
        _dragActive = false;
        if (_open && !_hovering) { _closeTimer.Stop(); _closeTimer.Start(); }
    }

    private void Pill_Drop(object sender, DragEventArgs e)
    {
        _dragActive = false;
        if (!_s.BoringShelf) return;
        if (e.Data.GetData(DataFormats.FileDrop) is string[] files)
        {
            _shelf.Add(files);
            SelectTab(NotchTab.Shelf);
        }
        e.Handled = true;
    }

    // ============================================================= sneak peeks
    private void ShowSneak(SneakKind kind, double seconds)
    {
        if (_open || _hiddenByFullscreen) return;
        _sneak = kind;
        _sneakTimer.Stop();
        _sneakTimer.Interval = TimeSpan.FromSeconds(Math.Max(0.5, seconds));
        _sneakTimer.Start();
        ApplyState(true);
    }

    private void OnTrackChanged()
    {
        if (!_s.EnableSneakPeek || !_media.IsPlaying) return;
        SneakTrackText.Text = string.IsNullOrWhiteSpace(_media.Artist)
            ? _media.Title
            : $"{_media.Title}  ·  {_media.Artist}";
        ShowSneak(SneakKind.Track, _s.WaitInterval);
    }

    private void OnPowerSourceChanged(bool plugged)
    {
        if (!_s.ShowPowerStatusNotifications) return;
        SneakBatteryIcon.Text = plugged ? "\uE945" : "\uE7E8";
        SneakBatteryIcon.Foreground = plugged ? ColorUtil.Brush(0x30, 0xD1, 0x58) : ColorUtil.Brush(0xE5, 0xE5, 0xEA);
        SneakBatteryText.Text = plugged ? $"Charging  ·  {_battery.Percent}%" : $"On battery  ·  {_battery.Percent}%";
        ShowSneak(SneakKind.Battery, 3);
    }

    private void OnVolumeChanged(float volume, bool muted)
    {
        if (!_s.HudReplacement) return;
        double v = muted ? 0 : Math.Clamp(volume, 0, 1);
        SneakVolumeIcon.Text = muted || v <= 0.001 ? "\uE74F" : (v < 0.34 ? "\uE992" : (v < 0.67 ? "\uE993" : "\uE767"));
        SneakVolumeFill.Width = 120 * v;
        SneakVolumeText.Text = $"{(int)Math.Round(v * 100)}%";
        ShowSneak(SneakKind.Volume, 1.6);
    }

    // ================================================================== details
    private void UpdateMini()
    {
        if (_media.AlbumArt != null)
        {
            var brush = new ImageBrush(_media.AlbumArt) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            MiniArt.Background = brush;
        }
        else
        {
            MiniArt.Background = ColorUtil.Brush(0x1C, 0x1C, 0x1E);
        }
    }

    private void UpdateBattery()
    {
        bool show = _battery.HasBattery && _s.ShowBatteryIndicator;
        BatteryPanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;

        BatteryText.Visibility = _s.ShowBatteryPercentage ? Visibility.Visible : Visibility.Collapsed;
        BatteryText.Text = $"{_battery.Percent}%";
        BoltIcon.Visibility = _battery.IsPluggedIn && _s.ShowPowerStatusIcons ? Visibility.Visible : Visibility.Collapsed;

        BatteryFill.Width = Math.Max(1, 19.0 * _battery.Percent / 100.0);
        BatteryFill.Background =
            _battery.IsPluggedIn ? ColorUtil.Brush(0x30, 0xD1, 0x58) :
            _battery.Percent <= 20 ? ColorUtil.Brush(0xFF, 0x45, 0x3A) :
            Brushes.White;
    }
}
