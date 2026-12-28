using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using static Bloom.Native.CoreAudio;

namespace Bloom.Native;

/// The volume of the default output or microphone, 0 to 100 as Windows' own slider shows it.
internal sealed record SoundVolume(double Percent, bool Muted);

/// One entry of Windows' volume mixer. A program can have several, a browser one for each of its processes: those with the
/// same Exe belong together (MixerApp).
internal sealed record SoundSession(string Id, string Name, string? Exe, bool SystemSounds, double Percent, bool Muted);

/// The default devices' volume, the devices and the mixer. Every call takes milliseconds and answers null, false or an
/// empty list instead of throwing.
internal static class Sound
{
    private static readonly PropertyKey DeviceName = new("a45c254e-df1c-4efd-8020-67d146a850e0", 14); // PKEY_Device_FriendlyName
    private static readonly PropertyKey EnumeratorName = new("a45c254e-df1c-4efd-8020-67d146a850e0", 24); // DEVPKEY_Device_EnumeratorName

    /// The level of the default device, muted when the one for calls is too. Null: there is no device.
    public static SoundVolume? Volume(bool mic) => Try(() =>
    {
        var endpoints = Endpoints(mic);
        return endpoints is [{ } main, ..] && main.GetMasterVolumeLevelScalar(out float level) == 0 && Muted(endpoints) is { } muted
            ? new SoundVolume(level * 100, muted) : null;
    });

    /// Leaves the muting as it is.
    public static bool SetVolume(bool mic, double percent) => Try(() =>
    {
        Guid context = Guid.Empty;
        return Endpoint(mic) is { } volume && volume.SetMasterVolumeLevelScalar(Scalar(percent), ref context) == 0;
    });

    /// The devices that are there and enabled, the default one marked.
    public static List<SystemControl.AudioDevice> Devices(bool mic) => Try(() =>
    {
        var all = Enumerator();
        string? main = IdOf(DefaultDevice(all, mic));
        var list = new List<SystemControl.AudioDevice>();
        foreach (var device in Active(all, mic))
        {
            if (IdOf(device) is not { } id) continue;
            string name = TextOf(device, DeviceName);
            list.Add(new(id, name.Length > 0 ? name : id, id == main) { Bluetooth = TextOf(device, EnumeratorName).StartsWith("BTH", StringComparison.Ordinal) });
        }
        return list;
    }) ?? [];

    // ── the mixer ───────────────────────────────────────────────────────────────────────────────
    /// The programs that play or have played since they started, on every output.
    public static List<SoundSession> Sessions() => Try(() =>
    {
        var list = new List<SoundSession>();
        EachSession(session =>
        {
            if (Read(session) is { } read) list.Add(read);
            return false;
        });
        return list;
    }) ?? [];

    public static bool SetSessionVolume(string id, double percent) => OnSession(id, volume =>
    {
        Guid context = Guid.Empty;
        return volume.SetMasterVolume(Scalar(percent), ref context) == 0;
    });

    public static bool SetSessionMuted(string id, bool muted) => OnSession(id, volume =>
    {
        Guid context = Guid.Empty;
        return volume.SetMute(muted ? 1 : 0, ref context) == 0;
    });

    private static bool OnSession(string id, Func<ISimpleAudioVolume, bool> set) => Try(() =>
    {
        bool done = false;
        EachSession(session =>
        {
            if (session.GetSessionInstanceIdentifier(out string own) != 0 || own != id) return false;
            done = set((ISimpleAudioVolume)session);
            return true;
        });
        return done;
    });

    /// Every session of every output until `use` says that it found its own. They are let go of at once: the mixer is read
    /// again with every change of a volume.
    private static void EachSession(Func<IAudioSessionControl2, bool> use)
    {
        foreach (var device in Active(Enumerator(), mic: false))
        {
            if (Activate<IAudioSessionManager2>(device) is not { } manager) continue;
            var sessions = CoreAudio.Sessions(manager);
            try
            {
                if (sessions.Exists(s => use(s))) return;
            }
            finally
            {
                sessions.ForEach(s => Marshal.ReleaseComObject(s));
            }
        }
    }

    /// Null: the session ended while it was read.
    private static SoundSession? Read(IAudioSessionControl2 session)
    {
        if (session.GetSessionInstanceIdentifier(out string id) != 0) return null;
        bool system = session.IsSystemSoundsSession() == 0;
        // a session shared by processes answers with a success code of its own and the first process
        string? exe = !system && session.GetProcessId(out uint pid) >= 0 && pid != 0 ? Win32.ProcessPath(pid) : null;
        _ = session.GetDisplayName(out string? given);
        var volume = (ISimpleAudioVolume)session;
        if (volume.GetMasterVolume(out float level) != 0 || volume.GetMute(out int muted) != 0) return null;
        return new SoundSession(id, NameOf(given, exe), exe, system, level * 100, muted != 0);
    }

    /// What the program calls itself, else the description in its file, else the file's name; "" when Windows knows none.
    private static string NameOf(string? given, string? exe)
    {
        if (given is ['@', ..])
        {
            var text = new StringBuilder(256);
            if (SHLoadIndirectString(given, text, text.Capacity, IntPtr.Zero) == 0) return text.ToString();
        }
        else if (!string.IsNullOrWhiteSpace(given)) return given;
        if (exe is null) return "";
        try
        {
            string? described = FileVersionInfo.GetVersionInfo(exe).FileDescription?.Trim();
            if (!string.IsNullOrEmpty(described)) return described;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            /* the file is gone or locked: its name does */
        }
        return Path.GetFileNameWithoutExtension(exe);
    }

    private static float Scalar(double percent) => (float)(Math.Clamp(percent, 0, 100) / 100);

    private static T? Try<T>(Func<T?> call)
    {
        try
        {
            return call();
        }
        catch (Exception e) when (e is COMException or InvalidCastException)
        {
            Core.Log.Error("sound", e);
            return default;
        }
    }

    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int SHLoadIndirectString(string source, StringBuilder text, int size, IntPtr reserved);
}
