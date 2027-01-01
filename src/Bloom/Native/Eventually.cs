using System;
using System.Threading;

namespace Bloom.Native;

/// For what Windows says yes to at once and does a moment later.
internal static class Eventually
{
    /// True as soon as `done` holds, which is asked every `step` ms for `most` ms; false: it still doesn't. Blocks.
    /// `wait` in a test: a made-up clock.
    public static bool Is(Func<bool> done, int most, int step, Action<int>? wait = null)
    {
        for (int waited = 0; !done(); waited += step)
        {
            if (waited >= most) return false;
            (wait ?? Thread.Sleep)(step);
        }
        return true;
    }
}
