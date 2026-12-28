using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// What HomeColumns draws on its plates, under the blocks: the hairline between two that share one, and while 홈 편집
/// drags a block the dashed slot where it would land.
internal sealed class HomePlateLines : FrameworkElement
{
    /// The slot's room inside its place, at its sides and at its ends.
    private const double SlotBeside = 1, SlotEnds = 1;

    /// A place too small for a slot to be seen in it.
    private const double SlotLeastWide = 40, SlotLeastHigh = 16;

    private IReadOnlyList<Rect> lines = [];
    private Rect slot = Rect.Empty, free = Rect.Empty;

    public HomePlateLines() => IsHitTestVisible = false;

    /// The hairlines, each a pixel high, and the slot's place (Rect.Empty: none).
    public void Show(IReadOnlyList<Rect> between, Rect landing, Rect? empty = null)
    {
        if (slot == landing && free == (empty ?? Rect.Empty) && lines.SequenceEqual(between)) return;
        free = empty ?? Rect.Empty;
        (lines, slot) = (between, landing);
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        foreach (var line in lines) dc.DrawRectangle(Theme.P.Line, null, line);
        if (!free.IsEmpty)
        {
            var ink = new Pen(Theme.P.Accent, 1.6) { DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0) };
            dc.DrawGeometry(new SolidColorBrush(Theme.P.Accent.Color with { A = 23 }), ink, SmoothBorder.Shape(Rect.Inflate(free, -1, -1), Radii.Raised));
            var middle = new Point(free.Left + free.Width / 2, free.Top + free.Height / 2);
            var mark = new Pen(Theme.P.TextDim, 2) { StartLineCap = PenLineCap.Round, EndLineCap = PenLineCap.Round };
            dc.DrawLine(mark, middle - new Vector(7, 0), middle + new Vector(7, 0));
            dc.DrawLine(mark, middle - new Vector(0, 7), middle + new Vector(0, 7));
        }
        if (slot.IsEmpty || slot.Width < SlotLeastWide || slot.Height < SlotLeastHigh) return;
        var dashed = new Pen(Theme.P.Accent, 1.6) { DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0) };
        dc.DrawGeometry(new SolidColorBrush(Theme.P.Accent.Color with { A = 23 }), dashed, SmoothBorder.Shape(Rect.Inflate(slot, -SlotBeside, -SlotEnds), Radii.Raised));
    }
}
