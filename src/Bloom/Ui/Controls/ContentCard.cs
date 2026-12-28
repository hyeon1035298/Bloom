using System.Windows;

namespace Bloom.Ui;

/// The card a view lies on between a window's bands, in a style that has it so (StyleBands.Card): what is read is read on it
/// and not on the bare glass, which keeps the bands and their controls. In any other style it is nothing: no ground, and no
/// room taken. With a child it holds the view; without one it lies behind parts laid out over it.
internal sealed class ContentCard : SmoothBorder
{
    /// A scroll bar (Launcher.ThinScroll) from the card's side, and from its two ends, clear of its round corners.
    private const double BarSide = 2, BarEnds = 14;

    private readonly Thickness edges;
    private readonly double past;
    private bool bare;

    /// `edges`: from the card to the sides of its place. `past`: how far the view in it goes past the card's left and right
    /// sides, for one that keeps more room beside its words than a card does.
    public ContentCard(Thickness edges, double past = 0)
    {
        (this.edges, this.past) = (edges, past);
        Role = () => Are ? Radii.Card : default;
        Look = _ => Dress();
    }

    private static bool Are => StyleForm.Now.Bands.Card;

    /// The room it takes from the view at each side now.
    public Thickness Edges => Are && !bare ? new(edges.Left - past, edges.Top, edges.Right - past, edges.Bottom) : default;

    /// What shows has cards of its own, which lie on the window themselves (the home's plates).
    public bool Bare
    {
        set
        {
            if (value == bare) return;
            bare = value;
            Dress();
        }
    }

    private void Dress()
    {
        bool shown = Are && !bare;
        Background = shown ? Theme.P.Card : null;
        Margin = shown ? edges : default;
        if (past > 0 && Child is FrameworkElement view) view.Margin = shown ? new Thickness(-past, 0, -past, 0) : default;
        RoomForBars(this, past);
    }

    /// The scroll bars in `holder`, which lies on such a card and goes `past` its right side, have their room as the style
    /// shown gives it.
    public static void RoomForBars(FrameworkElement holder, double past = 0)
    {
        if (Are == holder.Resources.Contains(Theme.ScrollRoom)) return;
        if (Are) holder.Resources[Theme.ScrollRoom] = new Thickness(0, BarEnds, BarSide + past, BarEnds);
        else holder.Resources.Remove(Theme.ScrollRoom);
    }
}
