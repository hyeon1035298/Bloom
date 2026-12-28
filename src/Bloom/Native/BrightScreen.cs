using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Native;

/// A monitor whose brightness can be asked, open for it: one on a cable over DDC/CI, which not every monitor answers, a
/// built-in one through Windows. It stays good until ScreenWatch tells of other monitors. A monitor on a cable announces
/// nothing: what its own buttons changed shows at the next Read. Talking to one takes tens to hundreds of milliseconds, so
/// keep them on a thread of their own, and of the levels a slider asks for meanwhile set only the last.
internal class BrightScreen(string id, string name, bool builtIn, bool primary) : IDisposable
{
    /// The same across restarts for the monitor on this connector (MonitorNames.AddonId).
    public string Id { get; } = id;
    /// What it calls itself, "" for a built-in one mostly.
    public string Name { get; } = name;
    public bool BuiltIn { get; } = builtIn;
    public bool Primary { get; } = primary;

    /// 0 to 100. Null: it does not let itself be asked, as one without DDC/CI, or with it off in its own menu. Blocks.
    public virtual int? Read() => PanelBrightness.Read();

    /// It answered the last Read, but named no brightness that could be set.
    public virtual bool IsUseless => false;

    /// Blocks. False: it did not take it.
    public virtual bool Set(int percent) => PanelBrightness.Set(Math.Clamp(percent, 0, 100));

    public virtual void Dispose() => GC.SuppressFinalize(this);

    /// The primary monitor first, then from left to right. Blocks.
    public static List<BrightScreen> Open() =>
        [.. MonitorNames.Read().OrderBy(s => (!s.Primary, s.X, s.Y)).Select(s => s.BuiltIn ? new BrightScreen(s.Id, s.Name, true, s.Primary) : new DdcScreen(s))];
}
