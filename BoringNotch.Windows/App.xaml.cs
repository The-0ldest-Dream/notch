using System;
using System.Threading;
using System.Windows;
using WinForms = System.Windows.Forms;

namespace BoringNotch;

public partial class App : Application
{
    private Mutex? _mutex;
    private WinForms.NotifyIcon? _tray;
    private SettingsWindow? _settingsWindow;

    public new static App Current => (App)Application.Current;
    public bool IsExiting { get; private set; }

    internal AppSettings Settings { get; private set; } = null!;
    internal MediaService Media { get; private set; } = null!;
    internal BatteryService Battery { get; private set; } = null!;
    internal VolumeService Volume { get; private set; } = null!;
    internal ShelfService Shelf { get; private set; } = null!;
    internal FullscreenDetector Fullscreen { get; private set; } = null!;
    internal NotchWindow? Notch { get; private set; }

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _mutex = new Mutex(true, "BoringNotch.Windows.SingleInstance.v1", out bool created);
        if (!created)
        {
            Shutdown();
            return;
        }

        DispatcherUnhandledException += (_, args) =>
        {
            Logger.Log(args.Exception, "Unhandled UI exception");
            args.Handled = true; // keep the notch alive
        };
        AppDomain.CurrentDomain.UnhandledException += (_, args) =>
            Logger.Log(args.ExceptionObject?.ToString() ?? "Unknown fatal error");

        Settings = AppSettings.Load();
        Media = new MediaService();
        Battery = new BatteryService();
        Volume = new VolumeService();
        Shelf = new ShelfService();
        Fullscreen = new FullscreenDetector();

        // keep the "launch at login" registry entry in sync with the setting
        if (Settings.LaunchAtLogin != StartupService.IsEnabled()) StartupService.Set(Settings.LaunchAtLogin);
        Settings.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(AppSettings.LaunchAtLogin)) StartupService.Set(Settings.LaunchAtLogin);
        };

        Notch = new NotchWindow(Settings, Media, Battery, Volume, Shelf, Fullscreen);
        Notch.Show();

        CreateTrayIcon();

        // Media session discovery is async; the notch is already on screen while it connects.
        _ = Media.InitializeAsync();
    }

    private void CreateTrayIcon()
    {
        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("Settings…", null, (_, _) => ShowSettings());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("Quit Boring Notch", null, (_, _) => ExitApp());

        System.Drawing.Icon? icon = null;
        try
        {
            if (!string.IsNullOrEmpty(Environment.ProcessPath))
                icon = System.Drawing.Icon.ExtractAssociatedIcon(Environment.ProcessPath);
        }
        catch { /* fall back to the default icon */ }

        _tray = new WinForms.NotifyIcon
        {
            Icon = icon ?? System.Drawing.SystemIcons.Application,
            Text = "Boring Notch",
            Visible = true,
            ContextMenuStrip = menu,
        };
        _tray.DoubleClick += (_, _) => ShowSettings();
    }

    public void ShowSettings()
    {
        _settingsWindow ??= new SettingsWindow(Settings, Shelf);
        if (!_settingsWindow.IsVisible) _settingsWindow.Show();
        if (_settingsWindow.WindowState == WindowState.Minimized) _settingsWindow.WindowState = WindowState.Normal;
        _settingsWindow.Activate();
    }

    private void ExitApp()
    {
        IsExiting = true;
        Settings?.Save();
        if (_tray != null)
        {
            _tray.Visible = false;
            _tray.Dispose();
        }
        _settingsWindow?.Close();
        Notch?.Close();
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _mutex?.ReleaseMutex(); } catch { }
        _mutex?.Dispose();
        base.OnExit(e);
    }
}
