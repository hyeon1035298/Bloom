using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// 홈 편집's drag out of the launcher: past its edge the blocks close up where the held one was, and its picture goes on
/// with the mouse, red with a bin on it (HomeThrow). Let go there it leaves the home, as by its − and to be taken back the
/// same way; back over the launcher it is held as before. A tile of the drawer is off the home already, and only comes back.
internal sealed partial class Launcher
{
    /// How far past the launcher's edge the mouse goes before what it holds is being thrown away: a drag along the edge
    /// is none.
    private const double ThrowFrom = 10;

    /// How much of a high block its picture out there shows: the bin stays near the mouse.
    private const double ThrownMost = 168;

    /// The block as it stands, before it is lifted: what is thrown away is told by its looks.
    private void PictureHeld(Hold h)
    {
        if ((h.Part ?? h.Block) is not { ActualWidth: > 0, ActualHeight: > 0 } what) return;
        var size = what.RenderSize;
        var dpi = VisualTreeHelper.GetDpi(this);
        var from = new Rect((Point)VisualTreeHelper.GetOffset(what), size); // a VisualBrush has it at its place in its parent
        if (h.Group is { Count: > 1 } group)
        {
            var bounds = Rect.Empty;
            foreach (string key in group) bounds.Union(h.Sheet.Box(key));
            h.GroupOffset = h.Sheet.Box(h.Key).Location - bounds.Location;
            h.Grab += h.GroupOffset;
            what = homeGrid;
            size = bounds.Size;
            from = Rect.Offset(bounds, VisualTreeHelper.GetOffset(what));
        }
        var drawn = new DrawingVisual();
        using (var dc = drawn.RenderOpen())
            dc.DrawRectangle(new VisualBrush(what) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = from }, null, new Rect(size));
        var picture = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX), (int)Math.Ceiling(size.Height * dpi.DpiScaleY), dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        picture.Render(drawn);
        picture.Freeze();
        (h.Look, h.LookSize) = (picture, size);
    }

    /// What is held at `p` (homeGrid's coordinates) is out of the launcher: its picture goes with the mouse there.
    private bool ThrownAt(Hold h, Point p)
    {
        if (h.Look is not { } look) return false;
        var at = homeGrid.TranslatePoint(p, layout);
        var room = new Rect(layout.RenderSize);
        room.Inflate(ThrowFrom, ThrowFrom);
        if (room.Contains(at))
        {
            if (h.Thrown is not null) TakeBack(h);
            return false;
        }
        if (h.Thrown is null)
        {
            h.Thrown = new HomeThrow(this, look, new Size(h.LookSize.Width, Math.Min(ThrownMost, h.LookSize.Height)), h.Grab);
            ShowHeld(h, false);
        }
        h.Thrown.Follow(layout.PointToScreen(at));
        return true;
    }

    /// Back over the launcher.
    private void TakeBack(Hold h)
    {
        h.Thrown!.Leave();
        h.Thrown = null;
        ShowHeld(h, true);
    }

    /// The held block as the launcher shows it, or nothing of it and no gap for it: the home as it would be without it.
    private void ShowHeld(Hold h, bool seen)
    {
        if (h.Plate is { } plate) plate.Visibility = seen ? Visibility.Visible : Visibility.Hidden;
        if (h.Part is { } part) part.Opacity = seen ? PartLeft : 0;
    }
}
