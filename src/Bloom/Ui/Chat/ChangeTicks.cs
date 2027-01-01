using System;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// One drawing per file, with a common scale across the list.
internal sealed class ChangeTicks : FrameworkElement
{
    private const int Count = 14;
    private const double Stroke = 2, Step = 6, Tall = 10;
    private readonly int added, changed;

    public ChangeTicks(int additions, int removals, long peak)
    {
        (added, changed) = Scale(additions, removals, peak);
        Width = (Count - 1) * Step + Stroke;
        Height = Tall;
        VerticalAlignment = VerticalAlignment.Center;
    }

    /// Round the total first so a full row always ends at the last tick. Keep at least one of each kind present.
    internal static (int Added, int Changed) Scale(int additions, int removals, long peak)
    {
        double total = (long)additions + removals;
        if (total == 0) return (0, 0);
        int leastAdded = additions > 0 ? 1 : 0, leastRemoved = removals > 0 ? 1 : 0;
        int used = Math.Max(leastAdded + leastRemoved, (int)Math.Round(Count * total / peak));
        return (Math.Clamp((int)Math.Round(used * (additions / total)), leastAdded, used - leastRemoved), used);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        Draw(Theme.P.Ok, 0, added);
        Draw(Theme.P.TextFaint, added, changed);
        Draw(Theme.P.Track, changed, Count);

        void Draw(Brush ink, int from, int to) =>
            StrokeRow.Draw(drawingContext, ink, [.. Enumerable.Range(from, to - from).Select(i => new Rect(i * Step, 0, Stroke, Tall))], Stroke / 2);
    }
}
