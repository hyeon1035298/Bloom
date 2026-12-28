using System;
using System.Threading;

namespace Bloom.App;

/// The Win key gives the launcher a head start, even before the dispatcher takes the key. Once a window
/// has the focus the whole app keeps it: hiding the launcher must not slow down the window it opened.
internal sealed class ForegroundWork(Action<bool> set)
{
    private readonly Lock gate = new();
    private bool launcher, active, raised, stopped;

    /// The hook thread as well as the UI thread. A pinned launcher gives up its turn on leaving its group.
    public void Launcher(bool on)
    {
        lock (gate)
        {
            launcher = on;
            Apply();
        }
    }

    public void Active(bool on)
    {
        lock (gate)
        {
            active = on;
            if (!on) launcher = false; // another app is in front, even before the launcher sees the outside click
            Apply();
        }
    }

    public void Stop()
    {
        lock (gate)
        {
            stopped = true;
            Apply();
        }
    }

    private void Apply()
    {
        bool want = !stopped && (launcher || active);
        if (raised == want) return;
        raised = want;
        set(want);
    }
}
