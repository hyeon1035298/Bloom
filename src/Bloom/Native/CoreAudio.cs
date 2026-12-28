using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace Bloom.Native;

/// Windows' Core Audio interfaces, and the devices behind them. `mic` everywhere: the input side (capture) instead of the
/// output side (render). Shared by the switches (SystemControl), the volumes (Sound) and their news (SoundWatch).
internal static class CoreAudio
{
    public static IMMDeviceEnumerator Enumerator() => (IMMDeviceEnumerator)new MMDeviceEnumerator();

    /// The device apps play on or record from unless they choose another one; null: there is none.
    public static IMMDevice? DefaultDevice(IMMDeviceEnumerator all, bool mic, int role = Multimedia) =>
        all.GetDefaultAudioEndpoint(mic ? 1 : 0, role, out var device) == 0 ? device : null;

    /// The devices that are there and enabled.
    public static List<IMMDevice> Active(IMMDeviceEnumerator all, bool mic)
    {
        var devices = new List<IMMDevice>();
        if (all.EnumAudioEndpoints(mic ? 1 : 0, 1 /* DEVICE_STATE_ACTIVE */, out var found) != 0 || found is null) return devices;
        _ = found.GetCount(out uint n);
        for (uint i = 0; i < n; i++)
            if (found.Item(i, out var device) == 0 && device is not null) devices.Add(device);
        return devices;
    }

    public static string? IdOf(IMMDevice? device) => device is not null && device.GetId(out string id) == 0 ? id : null;

    public static string TextOf(IMMDevice device, PropertyKey key) =>
        device.OpenPropertyStore(0 /* STGM_READ */, out var store) == 0 && store is not null ? PropertyStore.Text(store, key) : "";

    /// One of a device's interfaces, or null where it has none or is gone.
    public static T? Activate<T>(IMMDevice? device) where T : class
    {
        if (device is null) return null;
        Guid iid = typeof(T).GUID;
        return device.Activate(ref iid, 1 /* CLSCTX_INPROC_SERVER */, IntPtr.Zero, out object made) == 0 ? made as T : null;
    }

    /// The default device, and after it, for the microphone, the one Windows gives to calls where that is another.
    public static List<IMMDevice> DefaultDevices(IMMDeviceEnumerator all, bool mic)
    {
        var devices = new List<IMMDevice>();
        if (DefaultDevice(all, mic) is { } main) devices.Add(main);
        if (mic && DefaultDevice(all, mic, Communications) is { } calls &&
            !devices.Exists(d => ReferenceEquals(d, calls) || IdOf(d) is { } id && id == IdOf(calls))) devices.Add(calls);
        return devices;
    }

    /// Keep a slot even when a known device won't open. A missing answer is not a muted microphone, and the
    /// volume slider for the usual device must not move to the one for calls.
    public static List<IAudioEndpointVolume?> Endpoints(bool mic)
    {
        var volumes = new List<IAudioEndpointVolume?>();
        try
        {
            foreach (var device in DefaultDevices(Enumerator(), mic))
                volumes.Add(Activate<IAudioEndpointVolume>(device));
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Core.Log.Error("audio", e);
            volumes.Add(null);
        }
        return volumes;
    }

    /// The volume of the default device; null: there is no device.
    public static IAudioEndpointVolume? Endpoint(bool mic) => Endpoints(mic) is [var first, ..] ? first : null;

    /// Muted only when every one of them is, so that a microphone shown as off is off for calls too: one that is open or
    /// won't say makes it false. Null: none can be asked.
    internal static bool? Muted(List<IAudioEndpointVolume?> endpoints)
    {
        int asked = 0, muted = 0;
        foreach (var endpoint in endpoints)
        {
            if (endpoint is null || endpoint.GetMute(out int on) != 0) continue;
            asked++;
            if (on != 0) muted++;
        }
        return asked == 0 ? null : muted == endpoints.Count;
    }

    /// All of them, also after one refused; false when one did or there is none.
    internal static bool SetMuted(List<IAudioEndpointVolume?> endpoints, bool muted)
    {
        bool done = endpoints.Count > 0;
        Guid context = Guid.Empty;
        foreach (var endpoint in endpoints) done &= endpoint is not null && endpoint.SetMute(muted ? 1 : 0, ref context) == 0;
        return done;
    }

    /// The programs that play on an output or have played since they started.
    public static List<IAudioSessionControl2> Sessions(IAudioSessionManager2 manager)
    {
        var sessions = new List<IAudioSessionControl2>();
        if (manager.GetSessionEnumerator(out var all) != 0 || all is null) return sessions;
        _ = all.GetCount(out int n);
        for (int i = 0; i < n; i++)
        {
            if (all.GetSession(i, out object one) != 0 || one is not IAudioSessionControl2 session) continue;
            if (session.GetState(out int state) == 0 && state != SessionExpired) sessions.Add(session);
        }
        return sessions;
    }

    public const int Multimedia = 1, Communications = 2; // ERole
    public const int SessionExpired = 2; // AudioSessionState

    [ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
    private class MMDeviceEnumerator;

    [ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceEnumerator
    {
        [PreserveSig] int EnumAudioEndpoints(int flow, int stateMask, out IMMDeviceCollection devices);
        [PreserveSig] int GetDefaultAudioEndpoint(int flow, int role, out IMMDevice device);
        [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);
        [PreserveSig] int RegisterEndpointNotificationCallback(IMMNotificationClient client);
        [PreserveSig] int UnregisterEndpointNotificationCallback(IMMNotificationClient client);
    }

    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDeviceCollection
    {
        [PreserveSig] int GetCount(out uint count);
        [PreserveSig] int Item(uint index, out IMMDevice device);
    }

    [ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMDevice
    {
        [PreserveSig] int Activate(ref Guid iid, int context, IntPtr parameters, [MarshalAs(UnmanagedType.IUnknown)] out object iface);
        [PreserveSig] int OpenPropertyStore(int access, out IPropertyStore store);
        [PreserveSig] int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);
    }

    [ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolume
    {
        [PreserveSig] int RegisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        [PreserveSig] int UnregisterControlChangeNotify(IAudioEndpointVolumeCallback notify);
        [PreserveSig] int GetChannelCount(out uint count);
        [PreserveSig] int SetMasterVolumeLevel(float db, ref Guid context);
        [PreserveSig] int SetMasterVolumeLevelScalar(float level, ref Guid context);
        [PreserveSig] int GetMasterVolumeLevel(out float db);
        [PreserveSig] int GetMasterVolumeLevelScalar(out float level);
        [PreserveSig] int SetChannelVolumeLevel(uint channel, float db, ref Guid context);
        [PreserveSig] int SetChannelVolumeLevelScalar(uint channel, float level, ref Guid context);
        [PreserveSig] int GetChannelVolumeLevel(uint channel, out float db);
        [PreserveSig] int GetChannelVolumeLevelScalar(uint channel, out float level);
        [PreserveSig] int SetMute(int mute, ref Guid context);
        [PreserveSig] int GetMute(out int mute);
    }

    [ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioMeterInformation
    {
        [PreserveSig] int GetPeakValue(out float peak);
    }

    [ComImport, Guid("1CB9AD4C-DBFA-4C32-B178-C2F568A703B2"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioClient
    {
        [PreserveSig] int Initialize(int shareMode, uint flags, long buffer, long period, IntPtr format, IntPtr session);
        [PreserveSig] int GetBufferSize(out uint frames);
        [PreserveSig] int GetStreamLatency(out long latency);
        [PreserveSig] int GetCurrentPadding(out uint frames);
        [PreserveSig] int IsFormatSupported(int shareMode, IntPtr format, out IntPtr closest);
        [PreserveSig] int GetMixFormat(out IntPtr format);
        [PreserveSig] int GetDevicePeriod(out long usual, out long least);
        [PreserveSig] int Start();
        [PreserveSig] int Stop();
    }

    /// With the two methods of IAudioSessionManager, which it extends, before its own.
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr session, uint flags, out IntPtr control);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr session, uint flags, out IntPtr volume);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator sessions);
        [PreserveSig] int RegisterSessionNotification(IAudioSessionNotification notify);
        [PreserveSig] int UnregisterSessionNotification(IAudioSessionNotification notify);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int count);
        [PreserveSig] int GetSession(int index, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }

    /// With the nine methods of IAudioSessionControl, which it extends, before its own.
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string? name);
        [PreserveSig] int SetDisplayName(IntPtr name, IntPtr context);
        [PreserveSig] int GetIconPath(out IntPtr path);
        [PreserveSig] int SetIconPath(IntPtr path, IntPtr context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(IntPtr group, IntPtr context);
        [PreserveSig] int RegisterAudioSessionNotification(IAudioSessionEvents events);
        [PreserveSig] int UnregisterAudioSessionNotification(IAudioSessionEvents events);
        [PreserveSig] int GetSessionIdentifier(out IntPtr id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, ref Guid context);
        [PreserveSig] int GetMute(out int mute);
    }

    // ── what Windows calls back ─────────────────────────────────────────────────────────────────
    [ComImport, Guid("7991EEC9-7E89-4D85-8390-6C703CEC60C0"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IMMNotificationClient
    {
        [PreserveSig] int OnDeviceStateChanged(IntPtr id, int state);
        [PreserveSig] int OnDeviceAdded(IntPtr id);
        [PreserveSig] int OnDeviceRemoved(IntPtr id);
        [PreserveSig] int OnDefaultDeviceChanged(int flow, int role, IntPtr id);
        [PreserveSig] int OnPropertyValueChanged(IntPtr id, PropertyKey key);
    }

    [ComImport, Guid("657804FA-D6AD-4496-8A60-352752AF4F89"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioEndpointVolumeCallback
    {
        [PreserveSig] int OnNotify(IntPtr data);
    }

    [ComImport, Guid("641DD20B-4D41-49CC-ABA3-174B9477BB08"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionNotification
    {
        [PreserveSig] int OnSessionCreated(IntPtr session);
    }

    [ComImport, Guid("24918ACC-64B3-37C1-8CA9-74A66E9957A8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IAudioSessionEvents
    {
        [PreserveSig] int OnDisplayNameChanged(IntPtr name, IntPtr context);
        [PreserveSig] int OnIconPathChanged(IntPtr path, IntPtr context);
        [PreserveSig] int OnSimpleVolumeChanged(float level, int muted, IntPtr context);
        [PreserveSig] int OnChannelVolumeChanged(uint channels, IntPtr levels, uint changed, IntPtr context);
        [PreserveSig] int OnGroupingParamChanged(IntPtr group, IntPtr context);
        [PreserveSig] int OnStateChanged(int state);
        [PreserveSig] int OnSessionDisconnected(int reason);
    }
}
