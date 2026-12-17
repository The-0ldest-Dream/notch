using System;
using System.Windows.Threading;
using BoringNotch.Native;

namespace BoringNotch;

/// <summary>
/// Detects a fullscreen app / game / video, so the notch can get out of the way
/// (macOS app: FullscreenMediaDetection + "Hide notch in fullscreen").
/// </summary>
public sealed class FullscreenDetector
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(1) };

    public bool IsFullscreen { get; private set; }
    public event Action? Changed;

    public FullscreenDetector()
    {
        _timer.Tick += (_, _) => Poll();
        _timer.Start();
    }

    private void Poll()
    {
        try
        {
            if (NativeMethods.SHQueryUserNotificationState(out int state) != 0) return;
            // 2 = QUNS_BUSY (fullscreen app), 3 = QUNS_RUNNING_D3D_FULL_SCREEN, 4 = QUNS_PRESENTATION_MODE
            bool fs = state == 2 || state == 3 || state == 4;
            if (fs == IsFullscreen) return;
            IsFullscreen = fs;
            Changed?.Invoke();
        }
        catch { /* ignore */ }
    }
}
