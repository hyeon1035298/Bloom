using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A block of the home as it lies on its plate, made for exactly the place it has: its head on the first line and what it
/// shows on those under it, so that the words of blocks beside each other stand on the same lines. It draws no plate.
internal sealed class HomeBlockView : Panel
{
    /// A folded block is as high as a head of its own needs.
    private const int Folded = 2;

    /// The fewest rows of a list beside what else it could show, and the most.
    private const int ListUsual = 4;
    public const int ListMost = 12;

    private readonly HomeSpot spot;
    private readonly FrameworkElement? head, body, under;
    private readonly bool whole, layers;

    /// How high block `s` can be on a plate `wide` across.
    public static HomeSpec SpecOf(Section s, double wide, bool face = false)
    {
        if (s.Layers is not { } layers || s.Collapsed) return Own(s, wide, face);
        // The least room must work for every face without a jump when the names turn.
        var spec = Own(layers[0], wide, true);
        for (int i = 1; i < layers.Count; i++) spec = Stack(spec, Own(layers[i], wide, true));
        return spec;
    }

    // The taller usual size wins regardless of which name is first.
    internal static HomeSpec Stack(HomeSpec a, HomeSpec b) => a.Usual >= b.Usual ? a.With(b) : b.With(a);

    private static HomeSpec Own(Section s, double wide, bool stack = false)
    {
        if (s.Collapsed) return HomeSpec.Of([Folded]) with { Closed = true };
        if (s is { Strip: false, Items: [{ Kind: ItemKind.Setting }] }) return HomeSpec.Of([1]).UpTo(6).Raised(HomeSpot.Around(stack ? HomeHead.Small : HeadOf(s))); // off until that is set: one line, no room for a list
        var spec = s.Size?.Invoke(HomeSpot.Words(wide)) ?? ListOf(s.Items.Count);
        if (s.HomeKey == "usage" && spec.Least > 3 && spec.Highest >= 2 * spec.Least)
            spec = HomeSpec.Between(spec.Least, spec.Least, 2 * spec.Least, spec.Wide, spec.Stiff).UpTo(spec.Widest).With(spec); // a line per name and another for the ruler and its words, if they fit
        if (s.HomeKey == Home.SystemKey && (s.HomeParts is { Count: > 1 } || s.Items.Exists(i => i.Id == "sys:mute")))
            spec = KeepKeys(spec, 4); // a column of levels needs four rows under the heading for its keys
        if (s.HomeKey is { } key && PcPart.OnHome(key) is { Shape: PcPartShape.Fader } part && part != PcPart.Brightness)
        {
            // On its own plate the keys start at 132 dip beside the line, 168 below it.
            int least = wide < LevelPlaces.BesideFrom ? 4 : 3;
            spec = KeepKeys(spec, least);
        }
        return spec.Raised(HomeSpot.Around(stack ? HomeHead.Small : HeadOf(s)));

        // Raising the minimum must not add any heights between the designs the block supplied.
        static HomeSpec KeepKeys(HomeSpec spec, int rows) => spec.With(HomeSpec.Of([rows], spec.Wide, spec.Stiff).UpTo(spec.Widest));
    }

    /// The heights of a list of `count` things: a row for each.
    public static HomeSpec ListOf(int count, double wide = HomeSpec.RowsWide) => HomeSpec.Between(1, Math.Clamp(count, 1, ListMost), Math.Min(count, ListUsual), wide).UpTo(6).Fills();

    /// The head of block `s`: as set for it, else as its kind has it.
    public static HomeHead HeadOf(Section s) => s.LayerKeys is not null ? HomeHead.Small : s.Title is null ? HomeHead.None : s.Collapsed ? HomeHead.Small : s.Head ?? (s.Strip ? HomeHead.None : HomeHead.Small);

    /// `fold`: what a click on the head of a folded block does.
    public HomeBlockView(Section s, HomeSpot at, Action? fold = null)
    {
        spot = at with { Head = HeadOf(s) };
        layers = s.LayerKeys is not null;
        var content = ContentSpot;
        var shows = s.Collapsed ? default : s.Lay?.Invoke(content) ?? HomeBody.Of(Math.Min(content.Rows, s.Items.Count));
        if ((under = shows.Under) is not null) Children.Add(under);
        if (layers) Children.Add(head = new HomeLayerNames(s, spot.Inner, fold));
        else if (spot.Head != HomeHead.None && !shows.Headless) Children.Add(head = Section2.HomeHead(s, spot.Head, fold, shows.Choice));
        if (s.Collapsed) return;
        (Rows, whole) = (shows.Rows, shows.Whole);
        body = shows.Card ?? (Into = shows.Into ?? new StackPanel());
        Children.Add(body);
    }

    public FavStrip? Icons => body as FavStrip;
    internal HomeLayerNames? Names => head as HomeLayerNames;

    private HomeSpot ContentSpot => layers ? spot with { Head = HomeHead.None, Modules = spot.Modules - 1 } : spot;

    /// How large it was made.
    public Size Made => Plate.Size;

    private CornerRadius? clipped;

    // The tone under a heading, or a picture reaching the edge, follows the plate, including a corner of the page.
    public void Round(CornerRadius corners)
    {
        if ((under is null && !whole) || clipped == corners) return;
        clipped = corners;
        var shape = SmoothBorder.Shape(Plate, corners);
        if (under is not null) under.Clip = shape;
        if (whole && body is not null) body.Clip = shape;
    }

    /// How many of the block's items it shows, and the panel their rows go into (Add).
    public int Rows { get; }
    public Panel? Into { get; }

    public void Add(Row row)
    {
        row.Margin = default;
        Into!.Children.Add(row);
        // A panel of tiles only knows its natural height once it has its rows.
    }

    /// Whether what it shows needs no more height than its place has (asked while the block is tried out, not on the home).
    public bool Fits()
    {
        if (body is null) return true;
        body.Measure(new Size(BodyBox.Width, double.PositiveInfinity));
        double needs = body.DesiredSize.Height;
        body.Measure(BodyBox.Size);
        return needs <= BodyBox.Height + 0.5;
    }

    protected override Size MeasureOverride(Size available)
    {
        under?.Measure(Plate.Size);
        head?.Measure(HeadBox.Size);
        body?.Measure(BodyBox.Size);
        return Plate.Size;
    }

    protected override Size ArrangeOverride(Size final)
    {
        under?.Arrange(Plate);
        head?.Arrange(HeadBox);
        body?.Arrange(BodyBox);
        return final;
    }

    private Rect Plate => new(0, 0, spot.Wide, HomeGrid.High(spot.Modules));

    private Rect HeadBox => new(HomeSpot.Side, HomeGrid.Gap, spot.Inner, (int)spot.Head * HomeGrid.Module);

    private Rect BodyBox
    {
        get
        {
            if (whole && layers) return new Rect(0, HomeGrid.Module, spot.Wide, Math.Max(0, Plate.Height - HomeGrid.Module));
            if (whole) return Plate;
            double side = Into is null ? HomeSpot.Side : HomeSpot.RowSide;
            return new(side, HeadBox.Bottom, Math.Max(0, spot.Wide - 2 * side), spot.Body);
        }
    }
}
