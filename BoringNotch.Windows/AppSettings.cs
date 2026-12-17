using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Windows.Threading;

namespace BoringNotch;

public enum HideNotchOption { Always, NowPlayingOnly, Never }

/// <summary>
/// All user settings. Names and defaults follow the macOS app's Defaults.Keys where an equivalent exists.
/// Persisted to %APPDATA%\BoringNotch\settings.json.
/// </summary>
public sealed class AppSettings : INotifyPropertyChanged
{
    public event PropertyChangedEventHandler? PropertyChanged;

    private void Set<T>(ref T field, T value, [CallerMemberName] string? name = null)
    {
        if (Equals(field, value)) return;
        field = value;
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }

    // ---- General / behaviour -------------------------------------------------
    private bool _launchAtLogin;
    public bool LaunchAtLogin { get => _launchAtLogin; set => Set(ref _launchAtLogin, value); }

    private bool _openOnHover = true;
    public bool OpenOnHover { get => _openOnHover; set => Set(ref _openOnHover, value); }

    private double _minimumHoverDuration = 0.3;
    public double MinimumHoverDuration { get => _minimumHoverDuration; set => Set(ref _minimumHoverDuration, value); }

    private bool _enableGestures = true;
    public bool EnableGestures { get => _enableGestures; set => Set(ref _enableGestures, value); }

    private HideNotchOption _hideInFullscreen = HideNotchOption.NowPlayingOnly;
    public HideNotchOption HideInFullscreen { get => _hideInFullscreen; set => Set(ref _hideInFullscreen, value); }

    private bool _hideFromScreenRecording;
    public bool HideFromScreenRecording { get => _hideFromScreenRecording; set => Set(ref _hideFromScreenRecording, value); }

    // ---- Appearance ----------------------------------------------------------
    private double _closedWidth = 200;
    public double ClosedWidth { get => _closedWidth; set => Set(ref _closedWidth, value); }

    private double _closedHeight = 32;
    public double ClosedHeight { get => _closedHeight; set => Set(ref _closedHeight, value); }

    private bool _cornerRadiusScaling = true;
    public bool CornerRadiusScaling { get => _cornerRadiusScaling; set => Set(ref _cornerRadiusScaling, value); }

    private bool _enableShadow = true;
    public bool EnableShadow { get => _enableShadow; set => Set(ref _enableShadow, value); }

    private bool _lightingEffect = true;
    public bool LightingEffect { get => _lightingEffect; set => Set(ref _lightingEffect, value); }

    // ---- Media ---------------------------------------------------------------
    private bool _useMusicVisualizer = true;
    public bool UseMusicVisualizer { get => _useMusicVisualizer; set => Set(ref _useMusicVisualizer, value); }

    private bool _coloredSpectrogram = true;
    public bool ColoredSpectrogram { get => _coloredSpectrogram; set => Set(ref _coloredSpectrogram, value); }

    private bool _enableSneakPeek;
    public bool EnableSneakPeek { get => _enableSneakPeek; set => Set(ref _enableSneakPeek, value); }

    private double _waitInterval = 3;
    public double WaitInterval { get => _waitInterval; set => Set(ref _waitInterval, value); }

    private bool _showShuffleAndRepeat;
    public bool ShowShuffleAndRepeat { get => _showShuffleAndRepeat; set => Set(ref _showShuffleAndRepeat, value); }

    // ---- Battery -------------------------------------------------------------
    private bool _showBatteryIndicator = true;
    public bool ShowBatteryIndicator { get => _showBatteryIndicator; set => Set(ref _showBatteryIndicator, value); }

    private bool _showBatteryPercentage = true;
    public bool ShowBatteryPercentage { get => _showBatteryPercentage; set => Set(ref _showBatteryPercentage, value); }

    private bool _showPowerStatusIcons = true;
    public bool ShowPowerStatusIcons { get => _showPowerStatusIcons; set => Set(ref _showPowerStatusIcons, value); }

    private bool _showPowerStatusNotifications = true;
    public bool ShowPowerStatusNotifications { get => _showPowerStatusNotifications; set => Set(ref _showPowerStatusNotifications, value); }

    // ---- HUD -----------------------------------------------------------------
    private bool _hudReplacement;
    public bool HudReplacement { get => _hudReplacement; set => Set(ref _hudReplacement, value); }

    // ---- Shelf ---------------------------------------------------------------
    private bool _boringShelf = true;
    public bool BoringShelf { get => _boringShelf; set => Set(ref _boringShelf, value); }

    private bool _copyOnDrag;
    public bool CopyOnDrag { get => _copyOnDrag; set => Set(ref _copyOnDrag, value); }

    private bool _autoRemoveShelfItems;
    public bool AutoRemoveShelfItems { get => _autoRemoveShelfItems; set => Set(ref _autoRemoveShelfItems, value); }

    // ---- Calendar ------------------------------------------------------------
    private bool _showCalendar;
    public bool ShowCalendar { get => _showCalendar; set => Set(ref _showCalendar, value); }

    // ---- Persistence ---------------------------------------------------------
    private static string FilePath => System.IO.Path.Combine(Logger.Folder, "settings.json");
    private DispatcherTimer? _saveTimer;

    public static AppSettings Load()
    {
        AppSettings s;
        try
        {
            s = File.Exists(FilePath)
                ? JsonSerializer.Deserialize<AppSettings>(File.ReadAllText(FilePath)) ?? new AppSettings()
                : new AppSettings();
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Loading settings");
            s = new AppSettings();
        }

        s.PropertyChanged += (_, _) => s.ScheduleSave();
        return s;
    }

    private void ScheduleSave()
    {
        // Debounce: sliders raise a lot of changes while dragging.
        _saveTimer ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _saveTimer.Tick -= SaveTick;
        _saveTimer.Tick += SaveTick;
        _saveTimer.Stop();
        _saveTimer.Start();
    }

    private void SaveTick(object? sender, EventArgs e)
    {
        _saveTimer?.Stop();
        Save();
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(Logger.Folder);
            File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Saving settings");
        }
    }
}
