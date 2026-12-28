using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// Over the corner of a job's picture in the lists: a turning ring while it runs, a dot when its run ended and nobody
/// looked at it since, nothing else.
internal sealed class StudioMark : Grid
{
    private const double Disc = 21, Ring = 13, Dot = 11, Inset = 4;

    private bool runs, fresh;

    public StudioMark()
    {
        HorizontalAlignment = HorizontalAlignment.Right;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(0, Inset, Inset, 0);
    }

    public void Show(bool running, bool unseen)
    {
        unseen &= !running;
        if (running == runs && unseen == fresh) return;
        (runs, fresh) = (running, unseen);
        Children.Clear();
        if (running)
        {
            Children.Add(new Ellipse { Width = Disc, Height = Disc, Fill = Theme.P.Solid });
            Children.Add(new WorkRing(Ring, 2, StudioInk.Mark) { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr("실행 중", "Running") });
        }
        else if (unseen) Children.Add(new Ellipse { Width = Dot, Height = Dot, Fill = StudioInk.Mark, Stroke = Theme.P.Solid, StrokeThickness = 2, ToolTip = Tr("새 결과", "New result") });
    }
}
