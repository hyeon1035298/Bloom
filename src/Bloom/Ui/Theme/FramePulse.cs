using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace Bloom.Ui;

/// Wait for the desktop's frame signal off the UI thread. A WPF animation clock would also make the
/// software render thread wait for presentation, often losing the next refresh after drawing.
internal sealed class FramePulse
{
    private const uint TimeoutMs = 50;
    private const int StackBytes = 256 * 1024;
    private readonly Dispatcher ui = Dispatcher.CurrentDispatcher;
    private readonly Action frame, fallback;
    private readonly AutoResetEvent asked = new(false);
    private long last = Stopwatch.GetTimestamp();
    private volatile bool ended;

    public FramePulse(Action<double?> tick)
    {
        frame = () =>
        {
            long now = Stopwatch.GetTimestamp();
            double step = Stopwatch.GetElapsedTime(last, now).TotalSeconds;
            last = now;
            tick(step);
        };
        fallback = () => tick(null);
        // Not the thread pool: work that blocks its threads would hold every movement still.
        new Thread(Wait, StackBytes) { IsBackground = true, Name = "frame pulse" }.Start();
    }

    // Only the UI asks for another signal. No queued frames behind layout or a wait loop while hidden.
    public void Next() => asked.Set();

    public void End()
    {
        ended = true;
        asked.Set();
    }

    private void Wait()
    {
        while (asked.WaitOne() && !ended && !ui.HasShutdownStarted)
        {
            bool ready;
            try
            {
                ready = DCompositionWaitForCompositorClock(0, IntPtr.Zero, TimeoutMs) == 0;
            }
            catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException) { ready = false; }
            ui.InvokeAsync(ready ? frame : fallback, DispatcherPriority.Render);
        }
    }

    [DllImport("dcomp.dll")]
    private static extern uint DCompositionWaitForCompositorClock(uint count, IntPtr handles, uint timeoutInMs);
}
