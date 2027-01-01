using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ui;

/// While the home is edited its blocks go to their new places (HomeGlide), and the plates under them, the lines on those
/// and the gap a held block opens go with them; what is pulled goes with the hand. The contents of a block are as large as
/// they were made; as much of them is to be seen as its place has come to. A block is known by its Tag from one drawing of
/// the home to the next, the gap by its columns, and a plate by the blocks on it.
internal sealed partial class HomeColumns
{
    /// How far past its box a block is left whole at the sides it is not cut at.
    private const double Uncut = 10000;

    /// What moves less than this is where it belongs (dip).
    private const double Still = 0.5;

    private bool glides;
    private HomeGlide? glide;
    internal bool Gliding => glides && glide?.Moving == true;
    private (double Wide, double High) glidIn; // the room the places were last laid out in
    private readonly Dictionary<object, (Rect Seen, Vector Speed)> coming = []; // where blocks are seen that the next layout puts somewhere else
    private readonly HashSet<string> landing = []; // … those that come from the hand, drawn smaller until they are there
    private readonly Dictionary<FrameworkElement, Rect> leaving = []; // blocks that are off the home, and the place each closes up to
    private double pulled; // so far the hand went that pulls at them, since the last layout
    private Dictionary<object, object> plateOf = []; // by a block or the gap, the plate it was last on

    /// The home is edited: what changes its place goes there.
    public bool Glides
    {
        get => glides;
        set
        {
            if (value == glides) return;
            glides = value;
            glide?.Forget();
            coming.Clear();
            landing.Clear();
            plateOf.Clear();
            foreach (var block in leaving.Keys) Children.Remove(block);
            leaving.Clear();
            InvalidateArrange();
        }
    }

    /// The next layout shows block `key` on its way from `seen`; `first`: only if nothing else has said so before. `speed`: how fast
    /// it was there, in dip a second. `whole`: it was drawn smaller as a whole, over the others.
    public void ComeFrom(string key, Rect seen, bool first = false, Vector speed = default, bool whole = false)
    {
        if (!glides || first && coming.ContainsKey(key)) return;
        coming[key] = (seen, speed);
        if (whole) landing.Add(key);
        else landing.Remove(key);
        InvalidateArrange();
    }

    /// Whether block `key` comes from the hand and is not there yet.
    public bool Lands(string key) => landing.Contains(key);

    /// Block `block` is off the home: it closes up where it stood and is gone then, or `atOnce`, as one is that was in the hand.
    public void TakeOff(FrameworkElement block, bool atOnce = false)
    {
        if (atOnce || !glides || !Motion.Moves || !IsVisible || block.Opacity == 0 || glide?.SeenAt(KeyOf(block)) is null) Children.Remove(block);
        else
        {
            leaving[block] = PlaceOf(block) with { Height = 0 };
            block.IsHitTestVisible = false;
            InvalidateArrange();
        }
    }

    /// Block `key` comes: if it is still on its way off, it goes on from there.
    public void Regain(string key)
    {
        if (leaving.Keys.FirstOrDefault(b => (string)b.Tag == key) is not { } block) return;
        leaving.Remove(block);
        Children.Remove(block);
    }

    /// How many of the children are only still on their way off.
    public int Leaving => leaving.Count;

    public void Clear()
    {
        leaving.Clear();
        Children.Clear();
    }

    /// Block `c`, which leaves, as far as it has closed up to `place`; null: it has.
    private Plate? Close(FrameworkElement c, Rect place)
    {
        var seen = glide!.At(c.Tag, place, quick: true);
        if (seen.Height < Still)
        {
            c.Opacity = 0;
            Dispatcher.BeginInvoke(() =>
            {
                if (leaving.Remove(c)) Children.Remove(c);
            }, DispatcherPriority.Loaded);
            return null;
        }
        Stand(new Standing(c, place, seen, false), level: -1);
        return new Plate(place, [c.Tag], seen, Leaves: true);
    }

    /// Where the block `key` is seen; null: it is not on the home.
    public Rect? SeenAt(string key) => glide?.SeenAt(key);

    /// Where `block` belongs, wherever it is seen now.
    public Rect PlaceOf(FrameworkElement block) => glides && glide?.PlaceOf(KeyOf(block)) is { } place ? place : new Rect((Point)VisualTreeHelper.GetOffset(block), block.RenderSize);

    /// How much of the height of `block` is to be seen now.
    public double SeenHeight(FrameworkElement block) => glides && glide?.SeenAt(KeyOf(block)) is { } seen ? seen.Height : block.RenderSize.Height;

    /// The block that `within` is in, or is; null: none.
    public FrameworkElement? BlockOver(DependencyObject within) => HomeGlide.PartOver(this, within);

    /// How far what is in one of the blocks has still to go.
    public Vector Ahead(DependencyObject within) =>
        glides && BlockOver(within) is { } block && glide?.SeenAt(KeyOf(block)) is { } seen ? PlaceOf(block).Location - seen.Location : default;

    /// The view was scrolled on by `dy` at once: the blocks come after it.
    public void Scrolled(double dy)
    {
        if (glides && dy != 0) glide?.Shift(dy);
    }

    private static object KeyOf(UIElement block) => (block as FrameworkElement)?.Tag ?? block;

    /// The places of a layout in a list `wide` wide begin.
    private void BeginGlide(double wide)
    {
        if (!glides) return;
        glide ??= new HomeGlide(this);
        glide.Begin(IsVisible && glidIn == (wide, Sheet!.Window.Height), pulled); // the launcher being sized takes them along
        pulled = 0;
        glidIn = (wide, Sheet!.Window.Height);
        foreach (var (key, seen) in coming) glide.ComeFrom(key, seen.Seen, seen.Speed);
        coming.Clear();
    }

    /// A block, where it belongs and where it is seen. `Lands`: it comes from the hand.
    private readonly record struct Standing(FrameworkElement Block, Rect Place, Rect Seen, bool Lands);

    /// The blocks where they are seen. Two that come over each other on their way do not show through: the one with farther to go is
    /// above, on a plate of its own. One from the hand is over them all until it is nearly there.
    private static void StandAll(List<Standing> blocks)
    {
        Standing[] order = [.. blocks.OrderBy(b => b.Lands).ThenBy(b => HomeGlide.Way(b.Seen, b.Place))];
        for (int i = 0; i < order.Length; i++)
        {
            var b = order[i];
            bool over = b.Lands ? !Rect.Inflate(b.Place, HomeGrid.Gap, HomeGrid.Gap).Contains(b.Seen)
                : b.Seen != b.Place && order.Take(i).Any(under => Rect.Intersect(under.Seen, b.Seen) is { Width: > Still, Height: > Still });
            Stand(b, over ? i : 0, over);
        }
    }

    /// Block `b` cut by its plate, or drawn smaller as a whole if it lands. `over`: it lies on a plate of its own over others.
    private static void Stand(Standing b, int level, bool over = false)
    {
        var (c, place, seen, lands) = b;
        var made = ViewOf(c)?.Made ?? place.Size;
        if (lands)
        {
            if (c.RenderTransform is not ScaleTransform small) c.RenderTransform = small = new ScaleTransform();
            small.ScaleX = small.ScaleY = Math.Min(1, Math.Min(seen.Width / place.Width, seen.Height / place.Height));
        }
        else if (c.RenderTransform is ScaleTransform) c.ClearValue(RenderTransformProperty);
        SetZIndex(c, level);
        if (c is Panel box) box.Background = over ? new SolidColorBrush(Theme.P.Card.Color with { A = 255 }) : null;
        bool low = !lands && seen.Height < made.Height - Still, narrow = !lands && seen.Width < made.Width - Still;
        if (over) c.Clip = SmoothBorder.Shape(new Rect(lands ? place.Size : seen.Size), Radii.Card);
        else if (low || narrow)
        {
            var cut = new RectangleGeometry(new Rect(-Uncut, -Uncut, Uncut + (narrow ? seen.Width : Uncut), Uncut + (low ? seen.Height : Uncut)));
            cut.Freeze();
            c.Clip = cut;
        }
        else if (c.Clip is not null) c.ClearValue(ClipProperty);
        var full = over && !lands ? seen.Size : place.Size;
        c.Arrange(new Rect(seen.Location, new Size(Math.Max(made.Width, full.Width), Math.Max(made.Height, full.Height))));
    }

    /// A plate's box, the blocks on it and where its first block is seen. `Leaves`: that is off the home.
    private sealed record Plate(Rect At, List<object> On, Rect First, bool Leaves = false);

    /// Where the plates are seen. One stays the same while a block on it does; one that parts from another, or comes with
    /// its block from elsewhere, comes from under that block.
    private List<Rect> SeenPlates(List<Plate> under)
    {
        if (!glides) return under.ConvertAll(p => p.At);
        var next = new Dictionary<object, object>();
        var taken = new HashSet<object>();
        var seen = new List<Rect>(under.Count);
        foreach (var plate in under)
        {
            object id = plate.On.Select(key => plateOf.GetValueOrDefault(key)).FirstOrDefault(was => was is not null && !taken.Contains(was)) ?? new object();
            taken.Add(id);
            foreach (object key in plate.On) next[key] = id;
            seen.Add(glide!.At(id, plate.At, plate.First, with: plate.On[0], quick: plate.Leaves));
        }
        plateOf = next;
        return seen;
    }
}
