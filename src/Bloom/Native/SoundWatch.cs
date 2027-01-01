using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using static Bloom.Native.CoreAudio;

namespace Bloom.Native;

/// What changed in the sound.
internal enum SoundNews
{
    /// The volume or the muting of a default device, also when Bloom set it.
    Volume,
    /// A program in the mixer began or ended playing, or its volume changed.
    Apps,
    /// A program came into the mixer or left it: its news have to be asked for again.
    Sessions,
    /// A device came or went, or another one is the default now: all news have to be asked for again.
    Devices,
}

/// Windows' news of the sound devices and the mixer there are now. After SoundNews.Sessions and SoundNews.Devices it is
/// closed and opened anew by whoever listens, before they read: what is new then is not in this one.
internal sealed class SoundWatch : IDisposable
{
    private readonly List<Action> ends = [];

    /// `tell` runs on Windows' own threads, two at a time too. It may not wait nor call the audio system: it leaves its news.
    /// A device that is gone or refuses is left out.
    public SoundWatch(Action<SoundNews> tell)
    {
        try
        {
            var all = Enumerator();
            var devices = new DeviceNews(tell);
            Bind(all.RegisterEndpointNotificationCallback(devices), () => all.UnregisterEndpointNotificationCallback(devices), all);
            foreach (var device in DefaultDevices(all, mic: false).Concat(DefaultDevices(all, mic: true)))
            {
                if (Activate<IAudioEndpointVolume>(device) is not { } volume) continue;
                var changed = new VolumeNews(tell);
                Bind(volume.RegisterControlChangeNotify(changed), () => volume.UnregisterControlChangeNotify(changed), volume);
            }
            foreach (var device in Active(all, mic: false))
                if (Activate<IAudioSessionManager2>(device) is { } manager) BindApps(manager, tell);
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Core.Log.Error("sound news", e);
        }
    }

    private void BindApps(IAudioSessionManager2 manager, Action<SoundNews> tell)
    {
        var started = new NewSession(tell);
        Bind(manager.RegisterSessionNotification(started), () => manager.UnregisterSessionNotification(started), manager);
        // Windows announces a new session only once the ones there are have been listed
        foreach (var session in Sessions(manager))
        {
            var events = new SessionNews(tell);
            Bind(session.RegisterAudioSessionNotification(events), () => session.UnregisterAudioSessionNotification(events), session);
        }
    }

    private void Bind(int answer, Func<int> unbind, object source) => ends.Add(() =>
    {
        if (answer == 0) _ = unbind();
        Marshal.ReleaseComObject(source);
    });

    /// Returns once a callback that is running has.
    public void Dispose()
    {
        for (int i = ends.Count - 1; i >= 0; i--) ends[i]();
        ends.Clear();
    }

    private sealed class DeviceNews(Action<SoundNews> tell) : IMMNotificationClient
    {
        private int Changed()
        {
            tell(SoundNews.Devices);
            return 0;
        }

        public int OnDeviceStateChanged(IntPtr id, int state) => Changed();

        public int OnDeviceAdded(IntPtr id) => Changed();

        public int OnDeviceRemoved(IntPtr id) => Changed();

        public int OnDefaultDeviceChanged(int flow, int role, IntPtr id) => Changed();

        public int OnPropertyValueChanged(IntPtr id, PropertyKey key) => 0;
    }

    private sealed class VolumeNews(Action<SoundNews> tell) : IAudioEndpointVolumeCallback
    {
        public int OnNotify(IntPtr data)
        {
            tell(SoundNews.Volume);
            return 0;
        }
    }

    private sealed class NewSession(Action<SoundNews> tell) : IAudioSessionNotification
    {
        public int OnSessionCreated(IntPtr session)
        {
            tell(SoundNews.Sessions);
            return 0;
        }
    }

    private sealed class SessionNews(Action<SoundNews> tell) : IAudioSessionEvents
    {
        private int Tell(SoundNews news)
        {
            tell(news);
            return 0;
        }

        public int OnDisplayNameChanged(IntPtr name, IntPtr context) => Tell(SoundNews.Apps);

        public int OnIconPathChanged(IntPtr path, IntPtr context) => 0;

        public int OnSimpleVolumeChanged(float level, int muted, IntPtr context) => Tell(SoundNews.Apps);

        public int OnChannelVolumeChanged(uint channels, IntPtr levels, uint changed, IntPtr context) => 0;

        public int OnGroupingParamChanged(IntPtr group, IntPtr context) => 0;

        public int OnStateChanged(int state) => Tell(state == SessionExpired ? SoundNews.Sessions : SoundNews.Apps);

        public int OnSessionDisconnected(int reason) => Tell(SoundNews.Sessions);
    }
}
