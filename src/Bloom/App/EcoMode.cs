using System.Threading;
using Bloom.Native;

namespace Bloom.App;

/// Windows' efficiency mode (EcoQoS) for Bloom's process while it waits hidden: Host turns it on after a brief delay
/// when no Bloom window shows and nothing it does is timed (a song it plays itself, a screen recording, a chat
/// answering), and off at once on every way in (the Win key on its own thread, the elevated helper's thread-pool tap,
/// a shortcut, the tray, another Bloom's signal) before a window is made, so opening never starts throttled. The
/// Win-key hook's thread is never throttled (WinKeyHook). Any thread.
internal static class EcoMode
{
    private static readonly Lock gate = new();
    private static bool on;
    private static long epoch;

    public static bool IsOn
    {
        get { lock (gate) return on; }
    }

    public static long Epoch => Volatile.Read(ref epoch);

    public static void Set(bool want)
    {
        lock (gate)
        {
            if (!want) Interlocked.Increment(ref epoch);
            if (want == on) return;
            on = want;
            _ = Win32.SetEcoQoS(want);
        }
    }

    public static void Off() => Set(false);
}
