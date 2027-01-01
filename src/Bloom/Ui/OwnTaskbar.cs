using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Native;
using Found = Bloom.Addons.TaskbarWindows.Found;

namespace Bloom.Ui;

/// Pill taskbar as a program of its own, which draws nothing in explorer: a pill a monitor and up to three islands along
/// the same edge, each a window. An auto-hiding pill slides past the edge and is hidden there while the islands show.
internal static class OwnTaskbar
{
    /// How far (DIP) off its edge a pill may float and still be along it.
    private const double AlongEdge = 32;

    internal enum Side { None, Left, Top, Right, Bottom }

    /// What shows of it on the monitor (its rectangle in px, at its scale), for the cards to keep clear of.
    public static Above Shown(Found found, Win32.RECT monitor, double scale) =>
        Clear(Seen(found.Pill), found.Islands.Select(Seen).OfType<Win32.RECT>(), monitor, scale);

    /// The island at the top or bottom of the monitor, the one nearest the middle when there are more; zero when none
    /// shows there.
    public static IntPtr IslandOn(Found found, Win32.RECT monitor, double scale) =>
        found.Islands.Select(h => (Window: h, Box: Seen(h)))
            .Where(i => i.Box is { } r && On(r, monitor) is not null && EdgeOf(r, monitor, scale) is Side.Top or Side.Bottom)
            .OrderBy(i => OffMiddle(i.Box!.Value, monitor)).Select(i => i.Window).FirstOrDefault();

    /// Whether the pill lies along the monitor's top, shown or hidden; null when it has no place yet.
    public static bool? AtTop(IntPtr pill, Win32.RECT monitor, double scale) =>
        pill != IntPtr.Zero && Win32.GetWindowRect(pill, out var r) && r.Right - r.Left > 1 ? EdgeOf(r, monitor, scale) == Side.Top : null;

    /// A window's rectangle on the monitor (px) in DIPs; null when nothing of it is there.
    public static Rect? Box(Win32.RECT window, Win32.RECT monitor, double scale) =>
        On(window, monitor) is { } r && scale > 0 ? new Rect(r.Left / scale, r.Top / scale, (r.Right - r.Left) / scale, (r.Bottom - r.Top) / scale) : null;

    /// The edge a pill or an island is on, also while it is past it. A long pill comes as near to the edges at its ends as
    /// to its own, so its shape goes first.
    internal static Side EdgeOf(Win32.RECT r, Win32.RECT monitor, double scale)
    {
        double reach = AlongEdge * scale;
        int left = r.Left - monitor.Left, right = monitor.Right - r.Right, top = r.Top - monitor.Top, bottom = monitor.Bottom - r.Bottom;
        var across = Math.Min(left, right) > reach ? Side.None : left <= right ? Side.Left : Side.Right;
        var along = Math.Min(top, bottom) > reach ? Side.None : top < bottom ? Side.Top : Side.Bottom;
        bool tall = r.Bottom - r.Top > r.Right - r.Left;
        return tall ? (across != Side.None ? across : along) : along != Side.None ? along : across;
    }

    /// The boxes (DIPs) of a pill and islands seen at these rectangles (px). What is along a side becomes one column as
    /// tall as the monitor: NoticePlacement moves the cards beside such a one, and over or under any other.
    internal static Above Clear(Win32.RECT? pill, IEnumerable<Win32.RECT> islands, Win32.RECT monitor, double scale)
    {
        Rect? bar = null;
        if (pill is { } p && Box(p, monitor, scale) is { } shown && EdgeOf(p, monitor, scale) is var edge)
        {
            bool upright = edge is Side.Left or Side.Right;
            if ((upright ? shown.Width : shown.Height) > NoticePlacement.TaskbarSliver) bar = upright ? Column(shown, edge, monitor, scale) : shown;
        }
        var level = new List<Rect>();
        foreach (var r in islands.OrderBy(r => OffMiddle(r, monitor)).ThenBy(r => r.Left))
        {
            if (Box(r, monitor, scale) is not { } box) continue;
            if (EdgeOf(r, monitor, scale) is (Side.Left or Side.Right) and var side)
            {
                var column = Column(box, side, monitor, scale);
                bar = bar is { } b ? Rect.Union(b, column) : column;
            }
            else level.Add(box);
        }
        return new Above(At(0), bar, At(1), At(2));
        Rect? At(int i) => i < level.Count ? level[i] : null;
    }

    /// The strip from the monitor's side through the box, by which NoticePlacement.Avoid tells the side. A little past the
    /// monitor, so that rounding never leaves it short of the work area.
    private static Rect Column(Rect box, Side side, Win32.RECT monitor, double scale)
    {
        double left = side == Side.Left ? (monitor.Left / scale) - 1 : box.Left, right = side == Side.Right ? (monitor.Right / scale) + 1 : box.Right;
        return new Rect(left, (monitor.Top / scale) - 1, right - left, ((monitor.Bottom - monitor.Top) / scale) + 2);
    }

    private static int OffMiddle(Win32.RECT r, Win32.RECT monitor) => Math.Abs(r.Left + r.Right - monitor.Left - monitor.Right);

    private static Win32.RECT? On(Win32.RECT r, Win32.RECT monitor)
    {
        var part = new Win32.RECT
        {
            Left = Math.Max(r.Left, monitor.Left),
            Top = Math.Max(r.Top, monitor.Top),
            Right = Math.Min(r.Right, monitor.Right),
            Bottom = Math.Min(r.Bottom, monitor.Bottom),
        };
        return part.Right > part.Left && part.Bottom > part.Top ? part : null;
    }

    private static Win32.RECT? Seen(IntPtr window) =>
        window != IntPtr.Zero && Win32.IsWindowVisible(window) && !Win32.Cloaked(window) && Win32.GetWindowRect(window, out var r) ? r : null;
}
