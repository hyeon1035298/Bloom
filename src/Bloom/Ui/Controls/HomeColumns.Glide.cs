using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// While the home is edited its blocks go to their new places (HomeGlide), and the plates under them, the lines on those
/// and the gap a held block opens go with them. A block has its new size at once; as much of it is to be seen as its place
/// has come to. A block is known by its Tag from one drawing of the home to the next, the gap by its columns, and a plate
/// by the blocks on it.
internal sealed partial class HomeColumns
{
    /// How far past its box a block is left whole at the sides it is not cut at.
    private const double Uncut = 10000;

    /// What moves less than this is where it belongs (dip).
    private const double Still = 0.5;

    private bool glides;
    private HomeGlide? glide;
    private (double Wide, double High) glidIn; // the room the places were last laid out in
    private readonly Dictionary<object, Rect> coming = []; // where blocks are seen that the next layout puts somewhere else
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
            plateOf.Clear();
            InvalidateArrange();
        }
    }

    /// An edge is under the mouse, and everything follows it at once.
    public bool Follows { get; set; }

    /// The next layout shows block `key` on its way from `seen`; `first`: only if nothing else has said so before.
    public void ComeFrom(string key, Rect seen, bool first = false)
    {
        if (!glides || first && coming.ContainsKey(key)) return;
        coming[key] = seen;
        InvalidateArrange();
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

    /// The next layout has block `key` where it belongs, or coming from where it was seen: what was said of it (ComeFrom)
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
        glide.Begin(IsVisible && !Follows && glidIn == (wide, Sheet!.Window.Height)); // the launcher being sized takes them along
        glidIn = (wide, Sheet!.Window.Height);
        foreach (var (key, seen) in coming) glide.ComeFrom(key, seen);
        coming.Clear();
    }

    /// Block `c`, which belongs at `place`, where it is seen.
    private static void Stand(UIElement c, Rect place, Rect seen)
    {
        bool low = seen.Height < place.Height - Still, narrow = seen.Width < place.Width - Still;
        if (low || narrow)
        {
            var cut = new RectangleGeometry(new Rect(-Uncut, -Uncut, Uncut + (narrow ? seen.Width : Uncut), Uncut + (low ? seen.Height : Uncut)));
            cut.Freeze();
            c.Clip = cut;
        }
        else if (c.Clip is not null) c.ClearValue(ClipProperty);
        c.Arrange(new Rect(seen.Location, place.Size));
    }

    /// A plate's box, the blocks on it and where its first block is seen.
    private sealed record Plate(Rect At, List<object> On, Rect First);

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
            seen.Add(glide!.At(id, plate.At, plate.First));
        }
        plateOf = next;
        return seen;
    }
}
