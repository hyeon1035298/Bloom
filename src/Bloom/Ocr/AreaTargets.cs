using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ocr;

/// What a click on the frozen screen can pick: the windows that were on it as it froze, front to back, and each monitor
/// where there is none. Kept for one pick only, and so are the names of the windows' apps.
internal sealed class AreaTargets
{
    private readonly IReadOnlyList<AreaTarget> windows;
    private readonly Func<IntPtr, string?> nameOf;
    private readonly Dictionary<IntPtr, string> names = new(); // empty while a name is being looked up

    /// `nameOf` gives a window's app its name, on a thread that may wait.
    public AreaTargets(IReadOnlyList<ScreenRect> monitors, IReadOnlyList<AreaTarget> windows, Func<IntPtr, string?>? nameOf = null)
    {
        (Monitors, this.windows) = (monitors, windows);
        this.nameOf = nameOf ?? OpenWindows.NameOf;
    }

    public IReadOnlyList<ScreenRect> Monitors { get; }

    /// A name that was being looked up is there.
    public event Action? Named;

    /// The windows on the screens now. A read of what Windows knows of each: no window is asked, so none can hold it up.
    public static AreaTargets Now(IReadOnlyList<ScreenRect> monitors)
    {
        var windows = new List<AreaTarget>();
        foreach (var (window, box, maximized) in SeenWindows.Now())
        {
            var seen = OnScreens(new ScreenRect(box.Left, box.Top, box.Right - box.Left, box.Bottom - box.Top), maximized, monitors);
            if (seen.Width >= SeenWindows.Least && seen.Height >= SeenWindows.Least) windows.Add(new AreaTarget(seen, window));
        }
        return new AreaTargets(monitors, windows);
    }

    /// As much of a window's `box` as the screens show. A maximized window is its monitor's: a frame that runs a few
    /// pixels over onto the next one is not followed there.
    internal static ScreenRect OnScreens(ScreenRect box, bool maximized, IReadOnlyList<ScreenRect> monitors)
    {
        if (monitors.Count == 0) return default;
        if (maximized) return AreaMath.Shared(box, AreaMath.MostOn(box, monitors));
        var parts = new List<ScreenRect>();
        foreach (var m in monitors)
            if (AreaMath.Shared(box, m) is { Width: > 0 } part) parts.Add(part);
        return AreaMath.Around(parts);
    }

    /// The window in front at (x, y), or the whole monitor there where no window is.
    public AreaTarget At(int x, int y)
    {
        foreach (var w in windows)
            if (w.Box.Has(x, y)) return w;
        foreach (var m in Monitors)
            if (m.Has(x, y)) return new AreaTarget(m);
        return new AreaTarget(AreaMath.MostOn(new ScreenRect(x, y, 1, 1), Monitors));
    }

    /// What a target is called: the window's app, as its program names it. Empty the first time a window is asked for:
    /// the name is read from the program's file, away from this thread, and Named tells when it is there.
    public string Name(AreaTarget target)
    {
        if (target.Whole) return Tr("화면 전체", "Full screen");
        if (names.TryGetValue(target.Window, out var name)) return name;
        names[target.Window] = "";
        _ = Look(target.Window);
        return "";
    }

    private async Task Look(IntPtr window)
    {
        try
        {
            if (await Task.Run(() => nameOf(window)) is not { Length: > 0 } name) return;
            names[window] = name;
            Named?.Invoke();
        }
        catch (Exception e)
        {
            Log.Error("window name", e); // the label keeps to the size
        }
    }
}
