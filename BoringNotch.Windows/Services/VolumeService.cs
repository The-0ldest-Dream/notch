using System;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace BoringNotch;

/// <summary>
/// Watches the master volume of the default playback device (Core Audio) so the notch can
/// show a volume HUD, like the macOS "HUD replacement". Windows' own volume flyout still
/// appears too - Windows gives apps no supported way to suppress it.
/// </summary>
public sealed class VolumeService
{
    private readonly DispatcherTimer _timer = new() { Interval = TimeSpan.FromMilliseconds(120) };
    private IAudioEndpointVolume? _endpoint;
    private float _last = -1;
    private bool _lastMuted;
    private int _tick;

    public bool Enabled
    {
        get => _timer.IsEnabled;
        set
        {
            if (value == _timer.IsEnabled) return;
            if (value) { _last = -1; _tick = 0; _timer.Start(); }
            else { _timer.Stop(); _endpoint = null; }
        }
    }

    /// <summary>Volume 0..1 and muted flag.</summary>
    public event Action<float, bool>? Changed;

    public VolumeService()
    {
        _timer.Tick += (_, _) => Poll();
    }

    private void Poll()
    {
        try
        {
            // Re-acquire the endpoint now and then: the default device can change (headphones, Bluetooth...).
            if (_endpoint == null || _tick++ % 40 == 0) _endpoint = AcquireEndpoint();
            if (_endpoint == null) return;

            _endpoint.GetMasterVolumeLevelScalar(out float volume);
            _endpoint.GetMute(out bool muted);

            bool changed = _last >= 0 && (Math.Abs(volume - _last) > 0.001f || muted != _lastMuted);
            _last = volume;
            _lastMuted = muted;
            if (changed) Changed?.Invoke(volume, muted);
        }
        catch
        {
            _endpoint = null;
        }
    }

    private static IAudioEndpointVolume? AcquireEndpoint()
    {
        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();
            enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device);
            var iid = typeof(IAudioEndpointVolume).GUID;
            device.Activate(ref iid, 23 /* CLSCTX_ALL */, IntPtr.Zero, out object o);
            return (IAudioEndpointVolume)o;
        }
        catch
        {
            return null;
        }
    }

    // ------------------------------------------------------- Core Audio interop
    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumeratorComObject { }

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice endpoint);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr client);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IMMDevice
    {
        [PreserveSig]
        int Activate(ref Guid iid, int clsCtx, IntPtr activationParams, [MarshalAs(UnmanagedType.IUnknown)] out object interfacePointer);
        [PreserveSig] int OpenPropertyStore(int access, out IntPtr properties);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetState(out int state);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    private interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int UnregisterControlChangeNotify(IntPtr notify);
        [PreserveSig] int GetChannelCount(out uint channelCount);
        [PreserveSig] int SetMasterVolumeLevel(float levelDb, ref Guid eventContext);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid eventContext);
        [PreserveSig] int GetMasterVolumeLevel(out float levelDb);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float levelDb, ref Guid eventContext);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid eventContext);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float levelDb);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid eventContext);
        [PreserveSig] int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);
    }
}
