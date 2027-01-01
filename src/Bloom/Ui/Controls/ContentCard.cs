using System.Windows;

namespace Bloom.Ui;

/// The card a view lies on between a window's bands, in a style that has it so (StyleBands.Card): what is read is read on it
/// and not on the bare glass, which keeps the bands and their controls. In any other style it is nothing: no ground, and no
/// room taken. With a child it holds the view; without one it lies behind parts laid out over it.
internal sealed class ContentCard : SmoothBorder
{
    /// Space above and below the scrollbar, clear of the card's rounded corners.
    private const double BarEnds = 14;

    private readonly Thickness edges;
    private readonly double past;
    private readonly bool toSides;
    private bool bare;

    /// `edges`: from the card to the sides of its place. `past`: how far the view in it goes past the card's left and right
    /// sides, for one that keeps more room beside its words than a card does.
    /// `toSides`: in Glass, use the whole width between the window's bands.
    public ContentCard(Thickness edges, double past = 0, bool toSides = false)
    {
        (this.edges, this.past, this.toSides) = (edges, past, toSides);
        Role = () => Are ? Radii.Card : default;
        Look = _ => Dress();
        // A frozen island cannot follow the palette in place. Catch up after time off the visual tree too.
        Loaded += (_, _) =>
        {
            Theme.Changed += Paint;
            Paint();
        };
        Unloaded += (_, _) => Theme.Changed -= Paint;
    }

    private static bool Are => StyleForm.Now.Bands.Card;
    private bool Shown => Are && !bare;
    private bool Flush => toSides && UiStyle.Key == UiStyle.GlassKey;

    /// The room it takes from the view at each side now.
    public Thickness Edges => !Shown ? default : Flush ? new(0, edges.Top, 0, edges.Bottom)
        : new(edges.Left - past, edges.Top, edges.Right - past, edges.Bottom);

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

    private void Paint() => Background = !Shown ? null : UiStyle.Lit ? LiquidLight.Island(Theme.P.Dark) : Theme.P.Card;

    private void Dress()
    {
        Paint();
        Margin = Flush ? Edges : Shown ? edges : default;
        if (past > 0 && Child is FrameworkElement view) view.Margin = Shown && !Flush ? new Thickness(-past, 0, -past, 0) : default;
        if (Are)
        {
            var room = BarRoom(Theme.ScrollMargin.Right + (Flush ? 0 : past));
            if (Resources[Theme.ScrollRoom] is not Thickness old || old != room) Resources[Theme.ScrollRoom] = room;
        }
        else if (Resources.Contains(Theme.ScrollRoom)) Resources.Remove(Theme.ScrollRoom);
    }

    internal static Thickness BarRoom(double right)
    {
        double ends = Are ? BarEnds : Theme.ScrollMargin.Top;
        return new Thickness(0, ends, right, ends);
    }
}
