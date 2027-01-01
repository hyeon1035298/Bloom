using System;
using System.Runtime.InteropServices;
using System.Threading;
using Bloom.Core;

namespace Bloom.Native;

/// Windows' own list of programs for a file; the one picked there opens it.
internal static class OpenWithDialog
{
    private const int OAIF_EXEC = 4;
    private const int Cancelled = unchecked((int)0x800704C7);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct OPENASINFO
    {
        public string pcszFile;
        public string? pcszClass;
        public int oaifInFlags;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern int SHOpenWithDialog(IntPtr owner, in OPENASINFO info);

    /// Returns at once: the list waits for a person, on a thread of its own that does not keep Bloom from quitting.
    public static void Show(string file)
    {
        if (Unattended.Holds("open with")) return;
        Win32.AllowSetForegroundWindow(-1); // the list is a window of another process
        var thread = new Thread(() =>
        {
            int hr = SHOpenWithDialog(IntPtr.Zero, new OPENASINFO { pcszFile = file, oaifInFlags = OAIF_EXEC });
            if (hr < 0 && hr != Cancelled) Log.Write($"open with failed 0x{hr:X8}");
        })
        { IsBackground = true, Name = "Bloom open with" };
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
    }
}
