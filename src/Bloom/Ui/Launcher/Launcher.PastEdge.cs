using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// What the tab and the panel of the earlier conversations (PastChats) grow out of, and where that ends. With the sidebar
/// hidden it is the window's edge, and the shape has a ground of its own. With the sidebar open it is the sidebar: the shape
/// begins where the sidebar's surface ends and is of that surface. A colour it is filled with; through glass the page under
/// it is cut away, as nothing drawn could be the same. A slide goes from the one to the other with it.
internal sealed partial class Launcher
{
    private EdgeCut pageCut = null!, dividerCut = null!, cardCut = null!, contentCut = null!;

    private void WirePastEdge()
    {
        (pageCut, dividerCut, cardCut, contentCut) = (new(workspacePage), new(railDivider), new(contentCard), new(content));
        past.Shape.Reshaped += JoinPast;
        LayoutUpdated += (_, _) => JoinPast(); // before the frame is drawn, whatever moved the shape or what it lies on
    }

    /// How far the sidebar is out: 0 hidden, 1 open.
    private double RailOut => railVisible ?? (railColumn.Width.Value > 0 ? 1 : 0);

    /// Where the surface of the open sidebar ends: at the first thing drawn over it, which is the page with its line, or the
    /// view's card where there is no such page.
    private double RailEnds => railHost.Width + (PageShown ? 0 : RailLine + contentCard.Margin.Left);

    /// The colour the sidebar lies on; null where the glass shows through.
    private Brush? RailColour => Opaque(workspaceBack.Background) ?? Opaque(frame.Background);

    private static Brush? Opaque(Brush? ground) => ground is SolidColorBrush { Color.A: byte.MaxValue } ? ground : null;

    /// The shape at its edge. It stays in the body, above the conversation and below its action menu, so the edge is told
    /// from there.
    private void AlignPast()
    {
        double open = RailOut;
        past.Margin = new Thickness(open * RailEnds - railColumn.Width.Value - layout.Margin.Left, 0, 0, 0);
        past.Shape.Ground = 1 - open;
    }

    /// The surface the shape is of, and the page as it leaves it. The conversation is cut only while the panel is out: the
    /// tab lies clear of it, and a clip would have every line that scrolls by drawn through a layer.
    private void JoinPast()
    {
        var shape = past.Shape is { IsVisible: true, Ground: < 1 } s ? s : null;
        if (shape is not null && (shape.Surface = RailColour) is not null) shape = null; // it covers what is under it
        if (shape is null && pageCut.Hole is null) return;
        pageCut.Follow(shape);
        cardCut.Follow(shape);
        dividerCut.Follow(railDivider.IsVisible ? shape : null);
        contentCut.Follow(shape is { Grown: > 0 } ? shape : null);
        workspacePage.Hole = pageCut.Hole;
        contentCard.Hole = cardCut.Hole;
        railDivider.Clip = dividerCut.Clip;
        content.Clip = contentCut.Clip;
    }
}
