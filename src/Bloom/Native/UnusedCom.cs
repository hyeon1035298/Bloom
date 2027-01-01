using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Bloom.Native;

/// The UI thread gives back its unused COM objects itself, in a quiet moment after each garbage collection. The runtime's
/// own way is a finalizer thread that enters the UI thread for them, and as long as it can't get in, every COM object made
/// there first sleeps for a tick of the clock (16 ms). While the Korean, Japanese or Chinese IME puts a syllable together,
/// WPF lays out inside the IME's call and nothing gets in; that layout makes one such object for each change it tells to
/// UI Automation, so typing in the search line stood still for a second and more with next to no work done.
internal static class UnusedCom
{
    /// On the UI thread, before it makes its first COM object: only those made after this are its own to give back.
    public static void GivenBackInQuiet(Dispatcher ui)
    {
        Thread.CurrentThread.DisableComObjectEagerCleanup();
        _ = new Collected(ui);
    }

    /// Used by nobody, so each collection ends it: the next one takes its place.
    private sealed class Collected(Dispatcher ui)
    {
        ~Collected()
        {
            if (ui.HasShutdownStarted || Environment.HasShutdownStarted) return;
            ui.BeginInvoke(DispatcherPriority.ApplicationIdle, Marshal.CleanupUnusedObjectsInCurrentContext);
            _ = new Collected(ui);
        }
    }
}
