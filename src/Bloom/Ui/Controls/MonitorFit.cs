using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;

namespace Bloom.Ui;

/// The PC's monitors made small to fit a box, all by the same measure and standing to each other as they do on the desk:
/// a pixel is Scale of the picture's. Between two monitors goes a little room the desktop does not have, for their frames
/// and names.
internal sealed record MonitorFit(IReadOnlyList<Rect> Boxes, double Scale, Size Size)
{
    /// `gap`: between two monitors; `under`: kept free under each one (its name).
    public static MonitorFit Of(IReadOnlyList<Rect> monitors, Size room, double gap, double under)
    {
        if (monitors.Count == 0) return new([], 0, new Size());
        double left = monitors.Min(m => m.Left), top = monitors.Min(m => m.Top);
        int[] columns = Places(monitors, (a, b) => a.Right <= b.Left), rows = Places(monitors, (a, b) => a.Bottom <= b.Top);
        double scale = double.PositiveInfinity;
        for (int i = 0; i < monitors.Count; i++)
            scale = Math.Min(scale, Math.Min((room.Width - columns[i] * gap) / (monitors[i].Right - left), (room.Height - under - rows[i] * (gap + under)) / (monitors[i].Bottom - top)));
        if (!(scale > 0) || double.IsInfinity(scale)) return new([], 0, new Size());
        var boxes = monitors.Select((m, i) => new Rect((m.Left - left) * scale + columns[i] * gap, (m.Top - top) * scale + rows[i] * (gap + under), m.Width * scale, m.Height * scale)).ToList();
        return new(boxes, scale, new Size(boxes.Max(b => b.Right), boxes.Max(b => b.Bottom) + under));
    }

    /// How many monitors stand one after another before each: 0 for the first of a line.
    private static int[] Places(IReadOnlyList<Rect> monitors, Func<Rect, Rect, bool> before)
    {
        var places = new int[monitors.Count];
        // each monitor comes after those before it, so as many rounds as there are monitors settle every chain
        for (int round = 1; round < monitors.Count; round++)
            for (int i = 0; i < monitors.Count; i++)
                for (int j = 0; j < monitors.Count; j++)
                    if (before(monitors[j], monitors[i])) places[i] = Math.Max(places[i], places[j] + 1);
        return places;
    }
}
