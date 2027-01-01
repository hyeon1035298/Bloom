using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// A Border whose rounded corners have continuous curvature (G2): each corner is a superellipse that leaves the edge
/// with no curvature at all and bends without a step, instead of a circular arc meeting the edge at a kink. Layout,
/// padding and hit-testing are Border's own; only the drawing differs. CornerRadius keeps its meaning (the radius a
/// circular corner of the same look would have); a radius of half the short side or more is a pill, its ends round.
internal class SmoothBorder : Border, IStyled
{
    internal ButtonPress? PressLook { get; set; }

    /// A chosen plane whose contents retain their window ink in high contrast.
    internal bool ChoiceOutline
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            if (Theme.P.ContrastTheme) InvalidateVisual();
        }
    }

    /// Its ground is still on its way to it (ChoiceList): it fills nothing itself until then, and is hit as before.
    internal bool GroundAway
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateVisual();
        }
    }

    /// A line drawn just inside the top edge (a button's light, a chosen segment's), clipped to the shape.
    public static readonly DependencyProperty TopLineProperty = DependencyProperty.Register(nameof(TopLine), typeof(Brush), typeof(SmoothBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    /// A line drawn just outside the edge, 1 px wide, round the same corners (the dark line round a menu).
    /// Not part of the card: layout and hit-testing stay inside it.
    public static readonly DependencyProperty OuterLineProperty = DependencyProperty.Register(nameof(OuterLine), typeof(Brush), typeof(SmoothBorder),
        new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));

    public Brush? OuterLine
    {
        get => (Brush?)GetValue(OuterLineProperty);
        set => SetValue(OuterLineProperty, value);
    }

    /// What is left out of its own fill and line, in its coordinates; what it holds is drawn whole. The geometry may change
    /// in place, which draws nothing else anew.
    public Geometry? Hole
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            InvalidateVisual();
        }
    }

    private Func<CornerRadius>? role;

    /// The corner a Radii role gives it, worked out now and again when the style changes while it is shown
    /// (Restyle): for what is built once and kept (a window's chrome, a tool, a notice). What is built anew on each
    /// theme change sets CornerRadius alone.
    public Func<CornerRadius>? Role
    {
        get => role;
        set
        {
            role = value;
            if (value is not null) CornerRadius = value();
        }
    }

    private Action<SmoothBorder>? look;

    /// Paints its style-dependent look (fill, lines) now and again on a style change (Restyle).
    public Action<SmoothBorder>? Look
    {
        get => look;
        set
        {
            look = value;
            value?.Invoke(this);
        }
    }

    /// The style changed: the corner and look it was given are worked out again.
    public virtual void Restyle()
    {
        if (role is not null) CornerRadius = role();
        look?.Invoke(this);
        InvalidateVisual();
    }

    public Brush? TopLine
    {
        get => (Brush?)GetValue(TopLineProperty);
        set => SetValue(TopLineProperty, value);
    }

    private Geometry? fill, stroke;
    private Size builtFor;
    private CornerRadius builtRadius;
    private double builtThickness = -1;

    // Lift drawn in software: the shadow's blur, drop and darkness, and its rings for the size built
    private (double blur, double depth, double opacity)? soft;
    private Geometry[]? rings;
    private const int RingCount = 14;

    /// A floating card's shadow (menus, the 더보기 panel), black, `depth` below it. With the GPU it is a
    /// DropShadowEffect. Drawn in software (GPU로 그리기 off, the default) that blur is worked out again on the CPU for
    /// any change inside the card, a row lit under the pointer too, and for each frame of its growth: about 13 ms a
    /// step and 190 ms an opening in the launcher (popup-perf), the menus lagging behind the pointer. There the card
    /// draws a soft shadow itself instead, rings around its shape fading out, which only a changed part redraws.
    public void Lift(double blur, double depth, double opacity)
    {
        layers = null;
        shadow = null;
        shadowDrawing = null;
        bool software = RenderOptions.ProcessRenderMode == System.Windows.Interop.RenderMode.SoftwareOnly || RenderCapability.Tier >> 16 == 0;
        if (software)
        {
            soft = (blur, depth, opacity);
            rings = null;
            InvalidateVisual();
        }
        else Effect = GpuShadow(blur, depth, opacity);
    }

    // the soft shadow (LiftSoft): its layers, the picture for the size and corner built, and the drawing it is drawn
    // through (what the card has drawn holds that drawing, not the picture: emptied, it lets the picture go without the
    // card being drawn again, which a closed popup never is); `clear`: the card is seen through, so none of it lies under it
    private SoftShadow[]? layers;
    private bool clear;
    private Geometry? around; // all but the card, for a clear one's shadow
    private (BitmapSource Picture, double Reach)? shadow;
    private (Size Size, double Radius) shadowFor;
    private DrawingGroup? shadowDrawing;

    /// The long, soft, tinted shadow under a floating card (GlassLook.Menu: a menu, the 더보기 panel), drawn from one
    /// picture made for the card's size (ShadowPicture), with the GPU or without: it is longer than Lift's rings can
    /// draw without bands, and coloured. `seenThrough`: only round the card, whose own fill does not hide it.
    public void LiftSoft(SoftShadow[] shadows, bool seenThrough = false)
    {
        if (!ReferenceEquals(layers, shadows)) (shadow, around) = (null, null);
        (layers, clear) = (shadows, seenThrough);
        Effect = null;
        soft = null;
        rings = null;
        IsVisibleChanged -= OnShown; // once, however often the look is given again
        IsVisibleChanged += OnShown;
        InvalidateVisual();
    }

    /// Off screen (its popup closed, its panel or window hidden) a card lets go of its picture, so a closed menu holds
    /// none (ShadowPicture keeps the few last used), and draws it again as it shows.
    private void OnShown(object? sender, DependencyPropertyChangedEventArgs e)
    {
        if (layers is null) return;
        if (IsVisible)
        {
            InvalidateVisual();
            return;
        }
        shadow = null;
        shadowDrawing?.Children.Clear();
    }

    /// Takes off the shadow Lift gave (a card set down after a drag).
    public void Unlift()
    {
        layers = null;
        shadow = null;
        shadowDrawing = null;
        soft = null;
        rings = null;
        Effect = null;
        InvalidateVisual();
    }

    // One frozen effect per look, shared by every card that has it (a page of icon cards, say).
    private static readonly Dictionary<(double, double, double), System.Windows.Media.Effects.DropShadowEffect> GpuShadows = [];

    private static System.Windows.Media.Effects.DropShadowEffect GpuShadow(double blur, double depth, double opacity)
    {
        lock (GpuShadows)
        {
            if (GpuShadows.TryGetValue((blur, depth, opacity), out var hit)) return hit;
            var e = new System.Windows.Media.Effects.DropShadowEffect { BlurRadius = blur, ShadowDepth = depth, Direction = 270, Opacity = opacity, Color = Colors.Black };
            e.Freeze();
            GpuShadows[(blur, depth, opacity)] = e;
            return e;
        }
    }

    /// The shadow every popup menu and dropdown list has.
    public void LiftMenu() => Lift(26, 6, 0.3);

    /// The drawn shadow is not part of the card: a click on it goes to whatever is under it (outside a popup: closes it).
    protected override HitTestResult? HitTestCore(PointHitTestParameters hit) =>
        (soft is not null || layers is not null) && !new Rect(RenderSize).Contains(hit.HitPoint) ? null : base.HitTestCore(hit);

    /// The soft shadow is drawn outside the card's box, and a card under a scale gets a clip to that box whenever the
    /// scaled size rounds to less than it asked for (at 150% a menu's shadow was gone but for the corners): no such
    /// clip on a card with that shadow, whose content is laid out to fit it anyway.
    protected override Geometry? GetLayoutClip(Size layoutSlotSize) => layers is not null ? null : base.GetLayoutClip(layoutSlotSize);

    protected override void OnRender(DrawingContext dc)
    {
        var size = new Size(ActualWidth, ActualHeight);
        if (size.Width <= 0 || size.Height <= 0) return;
        var cr = CornerRadius;
        if (cr.TopLeft + cr.TopRight + cr.BottomRight + cr.BottomLeft <= 0 && TopLine is null && soft is null && layers is null && OuterLine is null && PressLook is null && Hole is null && !GroundAway)
        {
            base.OnRender(dc);
            if (ChoiceOutline) SelectedTone.Outline(dc, size, cr);
            return;
        }
        double t = BorderBrush is null ? 0 : BorderThickness.Left;
        if (fill is null || size != builtFor || CornerRadius != builtRadius || t != builtThickness)
        {
            fill = Shape(new Rect(size), CornerRadius, 0);
            stroke = t > 0 ? Stroke(size, CornerRadius, t) : null;
            builtFor = size;
            builtRadius = CornerRadius;
            builtThickness = t;
            rings = null;
            around = null;
        }
        var scale = PressLook?.Scale;
        if (scale is not null)
        {
            dc.DrawGeometry(Brushes.Transparent, null, fill); // the press never shrinks its own hit target
            dc.PushTransform(scale);
        }
        if (soft is { } s) DrawSoftShadow(dc, size, s);
        if (layers is not null)
        {
            if (shadow is null || shadowFor != (size, CornerRadius.TopLeft))
            {
                shadow = ShadowPicture.For(size, CornerRadius.TopLeft, layers);
                shadowFor = (size, CornerRadius.TopLeft);
            }
            var (picture, reach) = shadow.Value;
            var over = new Rect(-reach, -reach, picture.PixelWidth, picture.PixelHeight);
            shadowDrawing ??= new DrawingGroup();
            using (var under = shadowDrawing.Open()) under.DrawImage(picture, over);
            if (clear) dc.PushClip(around ??= Without(over, fill));
            dc.DrawDrawing(shadowDrawing);
            if (clear) dc.Pop();
        }
        if (OuterLine is { } outer) dc.DrawGeometry(null, OuterPen(outer), OuterPath(size, CornerRadius));
        if ((GroundAway ? Brushes.Transparent : PressLook?.Face ?? Background) is { } bg) dc.DrawGeometry(bg, null, Hole is null ? fill : new CombinedGeometry(GeometryCombineMode.Exclude, fill, Hole));
        if (TopLine is { } top)
        {
            dc.PushClip(fill);
            dc.DrawRectangle(top, null, new Rect(0, 0, size.Width, 1));
            dc.Pop();
        }
        if (stroke is not null && BorderBrush is { } line)
        {
            if (Hole is not null) dc.PushClip(new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(new Rect(size)), Hole));
            dc.DrawGeometry(null, LinePen(line, t), stroke);
            if (Hole is not null) dc.Pop();
        }
        if (ChoiceOutline) SelectedTone.Outline(dc, size, cr);
        if (scale is not null) dc.Pop();
    }

    private static CombinedGeometry Without(Rect whole, Geometry shape)
    {
        var left = new CombinedGeometry(GeometryCombineMode.Exclude, new RectangleGeometry(whole), shape);
        left.Freeze();
        return left;
    }

    // the border's line, kept between renders (a row lit under the pointer, a card that grows): made again only for
    // another brush or thickness
    private Pen? pen;
    private Brush? penBrush;
    private double penThickness;

    private Pen LinePen(Brush line, double t)
    {
        if (pen is not null && ReferenceEquals(penBrush, line) && penThickness == t) return pen;
        pen = new Pen(line, t);
        // never frozen over a brush that is not: freezing a pen freezes its brush with it, and the palette's brushes are
        // recoloured in place (a new accent, the other theme), which the line follows through the pen
        if (line.IsFrozen) pen.Freeze();
        penBrush = line;
        penThickness = t;
        return pen;
    }

    private Pen? outerPen;
    private Geometry? outerPath;
    private (Size size, CornerRadius radius) outerFor;

    private Pen OuterPen(Brush line)
    {
        if (outerPen is not null && ReferenceEquals(outerPen.Brush, line)) return outerPen;
        outerPen = new Pen(line, 1);
        if (line.IsFrozen) outerPen.Freeze(); // see LinePen: the palette's brushes are recoloured in place
        return outerPen;
    }

    /// The outline grown by half a pixel, so a 1 px line on it lies wholly outside the shape.
    private Geometry OuterPath(Size size, CornerRadius r)
    {
        if (outerPath is not null && outerFor == (size, r)) return outerPath;
        outerPath = Shape(new Rect(-0.5, -0.5, size.Width + 1, size.Height + 1), Radii.Grown(r, 0.5));
        outerFor = (size, r);
        return outerPath;
    }

    /// RingCount copies of the shape, `depth` lower, from half the blur narrower to half the blur wider, laid over one
    /// another with the same faint black: where they all overlap it is about `opacity` dark, half that at the card's
    /// edge, fading to nothing at the widest, as a blur would. The card's own background covers the part under it.
    private void DrawSoftShadow(DrawingContext dc, Size size, (double blur, double depth, double opacity) s)
    {
        if (rings is null)
        {
            rings = new Geometry[RingCount];
            double reach = s.blur / 2;
            for (int i = 0; i < RingCount; i++)
            {
                double grow = reach * (1 - 2.0 * i / (RingCount - 1)); // +reach … −reach
                var cr = CornerRadius;
                var r = new Rect(-grow, s.depth - grow, Math.Max(0, size.Width + 2 * grow), Math.Max(0, size.Height + 2 * grow));
                rings[i] = Shape(r, new CornerRadius(cr.TopLeft + grow, cr.TopRight + grow, cr.BottomRight + grow, cr.BottomLeft + grow));
            }
        }
        // each layer's alpha so that RingCount of them come to `opacity`: 1 - (1 - a)^n = opacity
        double a = 1 - Math.Pow(1 - s.opacity, 1.0 / RingCount);
        var ink = RingInk(a);
        foreach (var g in rings) dc.DrawGeometry(ink, null, g);
    }

    private static readonly Dictionary<byte, SolidColorBrush> RingInks = new();

    private static SolidColorBrush RingInk(double alpha)
    {
        byte key = (byte)Math.Round(alpha * 255);
        lock (RingInks)
        {
            if (RingInks.TryGetValue(key, out var hit)) return hit;
            var b = new SolidColorBrush(Color.FromArgb(key, 0, 0, 0));
            b.Freeze();
            RingInks[key] = b;
            return b;
        }
    }

    private static readonly Dictionary<(double w, double h, double tl, double tr, double br, double bl), Geometry> Cache = new();

    /// The outline of `r` with smooth corners (each corner its own radius, less `inset` for a stroke drawn inside).
    public static Geometry Shape(Rect r, CornerRadius radius, double inset = 0)
    {
        double tl = Math.Max(0, radius.TopLeft - inset), tr = Math.Max(0, radius.TopRight - inset), br = Math.Max(0, radius.BottomRight - inset), bl = Math.Max(0, radius.BottomLeft - inset);
        if (tl + tr + br + bl <= 0) return new RectangleGeometry(r);
        var key = (r.Width, r.Height, tl, tr, br, bl);
        lock (Cache)
            if (r.X == 0 && r.Y == 0 && Cache.TryGetValue(key, out var hit)) return hit;
        var g = new StreamGeometry();
        using (var c = g.Open())
        {
            double w = r.Width, h = r.Height, x = r.X, y = r.Y;
            // each corner: where it starts, the direction along the edge (u) and toward the next edge (v)
            var corners = new (Point start, Vector u, Vector v, double radius)[]
            {
                (new Point(x, y + Reach(tl, w, h)), new Vector(0, -1), new Vector(1, 0), tl),
                (new Point(x + w - Reach(tr, w, h), y), new Vector(1, 0), new Vector(0, 1), tr),
                (new Point(x + w, y + h - Reach(br, w, h)), new Vector(0, 1), new Vector(-1, 0), br),
                (new Point(x + Reach(bl, w, h), y + h), new Vector(-1, 0), new Vector(0, -1), bl),
            };
            c.BeginFigure(corners[0].start, true, true);
            foreach (var (start, u, v, rad) in corners)
            {
                c.LineTo(start, true, false);
                Corner(c, start, u, v, rad, w, h);
            }
        }
        g.Freeze();
        lock (Cache)
            if (r.X == 0 && r.Y == 0)
            {
                if (Cache.Count >= 1024) Cache.Clear(); // a window dragged to many sizes
                Cache[key] = g;
            }
        return g;
    }

    private static readonly Dictionary<(double w, double h, double tl, double tr, double br, double bl, double t), Geometry> Strokes = new();

    /// The path of a border line `t` thick inside a `size` box (the outline moved in by half the line), shared by every
    /// border of that size, radius and line: the rows, cards and key caps of one kind.
    internal static Geometry Stroke(Size size, CornerRadius radius, double t)
    {
        var key = (size.Width, size.Height, radius.TopLeft, radius.TopRight, radius.BottomRight, radius.BottomLeft, t);
        lock (Strokes)
            if (Strokes.TryGetValue(key, out var hit)) return hit;
        var g = Shape(new Rect(t / 2, t / 2, Math.Max(0, size.Width - t), Math.Max(0, size.Height - t)), radius, t / 2);
        if (!g.IsFrozen) g.Freeze(); // a plain rectangle's: shared across borders (and the capture's own UI thread) as the others
        lock (Strokes)
        {
            if (Strokes.Count >= 1024) Strokes.Clear(); // a window dragged to many sizes
            Strokes[key] = g;
        }
        return g;
    }

    // The superellipse |x|^n + |y|^n = 1 with n = 2^1.32 in a box of 1.2 × the radius: the same size as the corner it
    // replaced (Figma's 60 % smoothing), within 0.006 of the radius. Each quarter is two cubics meeting at its middle:
    // the first leaves the edge flat (its control points on the edge, so no curvature there), the second is its mirror,
    // and the mirror makes the curvature the same on both sides of the middle. Off the true curve by 0.00012 of the box.
    private const double Box = 1.2;
    private const double Mid = 0.7575773280750414; // 2^(-1/n): where the curve crosses the box's diagonal
    private const double Near = 0.1706; // the first control point along the edge, fitted
    private const double Far = 2 * Mid - 1; // the second: on the edge, on the tangent through the middle

    /// How far along each edge a corner reaches: the superellipse's box, or a pill's half height.
    internal static double Reach(double radius, double w, double h)
    {
        if (radius <= 0) return 0;
        double max = Math.Min(w, h) / 2;
        return radius >= max ? max : Math.Min(radius * Box, max);
    }

    private static void Corner(StreamGeometryContext c, Point start, Vector u, Vector v, double radius, double w, double h)
    {
        if (radius <= 0) return;
        double max = Math.Min(w, h) / 2;
        if (radius >= max)
        {
            // a pill's end (or a circle): a round arc, as a G2 corner there would blunt it beside round knobs
            c.ArcTo(start + max * u + max * v, new Size(max, max), 0, false, SweepDirection.Clockwise, true, true);
            return;
        }
        double b = Math.Min(radius * Box, max);
        Point At(double along, double into) => start + b * along * u + b * into * v;
        c.BezierTo(At(Near, 0), At(Far, 0), At(Mid, 1 - Mid), true, true);
        c.BezierTo(At(1, 1 - Far), At(1, 1 - Near), At(1, 1), true, true);
    }
}
