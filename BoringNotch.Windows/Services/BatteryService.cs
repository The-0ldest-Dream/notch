using System;
using System.Windows.Threading;
using BoringNotch.Native;

namespace BoringNotch;

public sealed class BatteryService
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromSeconds(3) };

    public bool HasBattery { get; private set; }
    public bool IsPluggedIn { get; private set; }
    public bool IsCharging { get; private set; }
    public int Percent { get; private set; }

    public event Action? Changed;
    /// <summary>Raised when the charger is plugged in or removed. Argument = is plugged in.</summary>
    public event Action<bool>? PowerSourceChanged;

    public BatteryService()
    {
        Poll(first: true);
        _timer.Tick += (_, _) => Poll(first: false);
        _timer.Start();
    }

    private void Poll(bool first)
    {
        try
        {
            if (!NativeMethods.GetSystemPowerStatus(out var st)) return;

            bool has = (st.BatteryFlag & 128) == 0 && st.BatteryLifePercent != 255;
            bool plugged = st.ACLineStatus == 1;
            bool charging = (st.BatteryFlag & 8) != 0;
            int percent = has ? Math.Min(100, (int)st.BatteryLifePercent) : 0;

            bool pluggedChanged = plugged != IsPluggedIn;
            bool changed = has != HasBattery || plugged != IsPluggedIn || charging != IsCharging || percent != Percent;

            HasBattery = has;
            IsPluggedIn = plugged;
            IsCharging = charging;
            Percent = percent;

            if (changed) Changed?.Invoke();
            if (!first && has && pluggedChanged) PowerSourceChanged?.Invoke(plugged);
        }
        catch (Exception ex)
        {
            Logger.Log(ex, "Battery poll");
        }
    }
}
