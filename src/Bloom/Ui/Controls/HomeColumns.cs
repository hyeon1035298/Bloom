using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// The home's blocks in one to three columns side by side. How many: the count picked in 홈 편집 (Picked, 1–3) as far as
/// the list's width holds each at least ColumnMin; before a pick (0) one, or two once the list is TwoColumnWidth wide
/// (text keeps its size, so a zoomed launcher needs more room for them). A block's column is Column; one past those laid
/// out stands at the end of the last one, in its order. The blocks come in column by column (Core\Home.cs), so in one
/// column they stack in that order. A Foot (홈 편집's "+ 블록 추가") ends its column.
/// While 홈 편집 drags, the block held is out of its column (Lift: drawn where it was picked up, its RenderTransform
/// takes it along) and a gap opens where it would land (OpenGap), drawn as a dashed slot.
/// The columns share the width by Cuts (where each but the last ends, as fractions of the width; even by default), each
/// at least ColumnMin wide. A handle over each gap between two (HomeSplitter) drags it live and a double click puts them
/// back even; either way SplitSet tells the cuts to keep. The handles are the panel's own visuals, not among its
/// Children (the blocks).
internal sealed class HomeColumns : Panel
{
    /// The list's width (dip, after Bloom's zoom) from which a home with no count picked has two columns: the default
    /// launcher (760) has one, one about 1000 wide two.
    public const double TwoColumnWidth = 960;

    public static readonly DependencyProperty ColumnProperty = DependencyProperty.RegisterAttached("Column", typeof(int), typeof(HomeColumns),
        new FrameworkPropertyMetadata(0, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static int GetColumn(UIElement e) => (int)e.GetValue(ColumnProperty);

    public static void SetColumn(UIElement e, int column) => e.SetValue(ColumnProperty, column);

    public static readonly DependencyProperty FootProperty = DependencyProperty.RegisterAttached("Foot", typeof(bool), typeof(HomeColumns),
        new FrameworkPropertyMetadata(false, FrameworkPropertyMetadataOptions.AffectsParentMeasure));

    public static bool GetFoot(UIElement e) => (bool)e.GetValue(FootProperty);

    public static void SetFoot(UIElement e, bool foot) => e.SetValue(FootProperty, foot);

    /// The narrowest a column gets (dip): a row's icon, title and accessory, a widget's cards, the edit tools' pill, and
    /// 세션별 사용량's rows (their tail gives way before the title, NameTail).
    public const double ColumnMin = 360;

    /// The columns a list `width` wide shows: `picked` (1–3) as far as each is ColumnMin wide (at least one); none
    /// picked (0), two from TwoColumnWidth, else one.
    public static int Fit(double width, int picked)
    {
        if (picked <= 0) return width >= TwoColumnWidth ? 2 : 1;
        int room = double.IsFinite(width) ? (int)Math.Floor(width / ColumnMin) : picked;
        return Math.Clamp(room, 1, Math.Min(picked, Home.MaxColumns));
    }

    /// Even cuts for `count` columns: where each but the last ends (fractions of the width).
    public static double[] Even(int count) => Enumerable.Range(1, Math.Max(0, count - 1)).Select(i => (double)i / count).ToArray();

    /// Kept cuts as ones to lay `count` columns out by: rising, between 0 and 1 (not at either end), one fewer than the
    /// columns; else even (a settings file from before the handles has none, or one edited by hand).
    public static double[] Sane(IReadOnlyList<double>? cuts, int count)
    {
        if (cuts is null || cuts.Count != count - 1) return Even(count);
        double last = 0;
        foreach (double c in cuts)
        {
            if (!double.IsFinite(c) || c <= last || c >= 1) return Even(count);
            last = c;
        }
        return cuts.ToArray();
    }

    /// Where the columns start in a list `width` wide, and the list's end (count + 1 edges): each at the cut kept, held so
    /// every column is at least ColumnMin wide (a list too narrow for them all at their least: even).
    public static double[] Edges(double width, IReadOnlyList<double> cuts)
    {
        int count = cuts.Count + 1;
        var edges = new double[count + 1];
        edges[count] = width;
        if (width < count * ColumnMin)
        {
            for (int i = 1; i < count; i++) edges[i] = width * i / count;
            return edges;
        }
        for (int i = 1; i < count; i++)
            edges[i] = Math.Clamp(width * cuts[i - 1], edges[i - 1] + ColumnMin, width - (count - i) * ColumnMin);
        return edges;
    }

    /// The cuts with cut `i` put at `x` in a list `width` wide, held between its neighbours as Edges holds it.
    public static double[] CutAt(IReadOnlyList<double> cuts, int i, double x, double width)
    {
        var edges = Edges(width, cuts);
        int count = cuts.Count + 1;
        var next = cuts.ToArray();
        if (width < count * ColumnMin || !double.IsFinite(x)) return Even(count);
        next[i] = Math.Clamp(x, edges[i] + ColumnMin, edges[i + 2] - ColumnMin) / width;
        return next;
    }

    private int picked;

    /// The count picked in 홈 편집 (0: none, two from TwoColumnWidth).
    public int Picked
    {
        get => picked;
        set
        {
            if (value == picked) return;
            picked = value;
            InvalidateMeasure();
        }
    }

    private readonly Dictionary<int, double[]> cuts = new() { [2] = Even(2), [3] = Even(3) };

    /// Where `count` columns part (Sane keeps them so).
    public double[] CutsFor(int count) => count >= 2 && cuts.TryGetValue(count, out var c) ? c : [];

    /// Kept cuts for `count` columns, as the home is drawn.
    public void SetCuts(int count, IReadOnlyList<double>? kept)
    {
        if (count < 2) return;
        var next = Sane(kept, count);
        if (cuts.TryGetValue(count, out var now) && now.SequenceEqual(next)) return;
        cuts[count] = next;
        if (count == Count) InvalidateMeasure();
    }

    /// A handle being dragged (the cuts not kept yet).
    public bool Splitting => splitters.Any(s => s.Dragging);

    /// A handle let go after a drag, or double-clicked: the columns laid out and the cuts to keep for them (the Launcher
    /// saves them only when they changed).
    public event Action<int, double[]>? SplitSet;

    private readonly HomeSplitter[] splitters = new HomeSplitter[Home.MaxColumns - 1];

    public HomeColumns()
    {
        for (int i = 0; i < splitters.Length; i++)
        {
            int at = i;
            var s = new HomeSplitter();
            splitters[i] = s;
            AddVisualChild(s);
            s.Moved += x =>
            {
                if (at >= Count - 1) return;
                cuts[Count] = CutAt(CutsFor(Count), at, x, ActualWidth);
                InvalidateMeasure();
            };
            s.Done += () => SplitSet?.Invoke(Count, CutsFor(Count));
            s.Reset += ResetSplit;
        }
    }

    /// Back even (a handle double-clicked), told to be kept.
    public void ResetSplit()
    {
        if (Count < 2) return;
        cuts[Count] = Even(Count);
        InvalidateMeasure();
        SplitSet?.Invoke(Count, CutsFor(Count));
    }

    /// The blocks, then the handles over them.
    protected override int VisualChildrenCount => base.VisualChildrenCount + splitters.Length;

    protected override Visual GetVisualChild(int index) => index >= base.VisualChildrenCount ? splitters[index - base.VisualChildrenCount] : base.GetVisualChild(index);

    /// QA: the handle after column `i` (the first: between the first two).
    public HomeSplitter SplitterForQa(int i = 0) => splitters[i];

    /// QA: a column's width as laid out.
    public double ColumnWidthForQa(int column) => ColumnBox(column, ActualWidth).width;

    /// The columns as last laid out; Flipped when that changes (the edit tools' ▲ ▼ ‹ › and the feet go by it).
    public int Count { get; private set; } = 1;

    public event Action? Flipped;

    private UIElement? held; // the block 홈 편집 holds: out of its column
    private Point heldAt; // … drawn here (its place when it was picked up)
    private (int column, UIElement? below, double height)? gap; // the room where it would land: before `below`, else at its column's end
    private Rect gapBox; // … as laid out

    /// A block picked up (its column closes up behind it) or, null, the one held put back; either way no gap.
    public void Lift(UIElement? block)
    {
        held = block;
        if (block is not null) heldAt = (Point)VisualTreeHelper.GetOffset(block);
        gap = null;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// A gap `height` tall before `below`, or (null) at the end of its column (`column`, as laid out); 0: none.
    public void OpenGap(int column, UIElement? below, double height)
    {
        (int, UIElement?, double)? to = height > 0 ? (column, below, height) : null;
        if (gap.Equals(to)) return;
        gap = to;
        InvalidateMeasure();
        InvalidateVisual();
    }

    /// The gap as last laid out (Rect.Empty: none).
    public Rect GapBox => gap is null ? Rect.Empty : gapBox;

    private int Column(UIElement c) => Math.Clamp(GetColumn(c), 0, Count - 1);

    /// Where column `col` starts and how wide it is, in a list `width` wide.
    private (double x, double width) ColumnBox(int col, double width)
    {
        if (Count < 2) return (0, width);
        var edges = Edges(width, CutsFor(Count));
        col = Math.Clamp(col, 0, Count - 1);
        return (edges[col], edges[col + 1] - edges[col]);
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        int count = double.IsInfinity(availableSize.Width) ? 1 : Fit(availableSize.Width, picked);
        if (count != Count)
        {
            Count = count;
            Flipped?.Invoke();
        }
        double widest = 0;
        var tall = new double[Count];
        foreach (UIElement c in InternalChildren)
        {
            c.Measure(new Size(ColumnBox(Column(c), availableSize.Width).width, double.PositiveInfinity));
            widest = Math.Max(widest, c.DesiredSize.Width);
            if (c != held) tall[Column(c)] += c.DesiredSize.Height;
        }
        if (gap is { } g) tall[Math.Clamp(g.column, 0, Count - 1)] += g.height;
        foreach (var s in splitters) s.Measure(new Size(HomeSplitter.Thick, double.PositiveInfinity));
        return new Size(double.IsInfinity(availableSize.Width) ? widest : availableSize.Width, tall.Max());
    }

    /// Each column's blocks in order, the gap among them, then its foot; the held block where it was picked up; a handle
    /// over each gap between two columns (none in one).
    protected override Size ArrangeOverride(Size finalSize)
    {
        var y = new double[Count];
        void Open(int col)
        {
            var (x, width) = ColumnBox(col, finalSize.Width);
            gapBox = new Rect(x, y[col], width, gap!.Value.height);
            y[col] += gap.Value.height;
        }
        void Place(UIElement c)
        {
            int col = Column(c);
            var (x, width) = ColumnBox(col, finalSize.Width);
            c.Arrange(new Rect(x, y[col], width, c.DesiredSize.Height));
            y[col] += c.DesiredSize.Height;
        }
        foreach (UIElement c in InternalChildren)
        {
            if (c == held || GetFoot(c)) continue;
            if (gap is { } g && g.below == c) Open(Column(c));
            Place(c);
        }
        if (gap is { } end && end.below is null) Open(Math.Clamp(end.column, 0, Count - 1));
        foreach (UIElement c in InternalChildren)
            if (c != held && GetFoot(c)) Place(c);
        if (held is not null) held.Arrange(new Rect(heldAt.X, heldAt.Y, ColumnBox(Column(held), finalSize.Width).width, held.DesiredSize.Height));
        for (int i = 0; i < splitters.Length; i++)
        {
            double between = ColumnBox(i + 1, finalSize.Width).x;
            splitters[i].Arrange(i < Count - 1 ? new Rect(between - HomeSplitter.Thick / 2, 0, HomeSplitter.Thick, finalSize.Height) : new Rect(0, 0, 0, 0));
        }
        return finalSize;
    }

    /// The gap as a dashed slot in the accent, under the blocks (the held one floats over it).
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (gap is null || gapBox.Width < 40 || gapBox.Height < 16) return;
        var line = new Pen(Theme.P.Accent, 1.5) { DashStyle = new DashStyle(new[] { 4.0, 3.0 }, 0) };
        dc.DrawGeometry(Theme.P.AccentSoft, line, SmoothBorder.Shape(new Rect(gapBox.X + 12, gapBox.Y + 4, gapBox.Width - 24, gapBox.Height - 8), Radii.Card(10)));
    }

    /// The column as laid out under `x` (0 in one).
    public int ColumnAt(double x)
    {
        for (int col = Count - 1; col > 0; col--)
            if (x >= ColumnBox(col, ActualWidth).x) return col;
        return 0;
    }

    /// Where a block (or a card) let go at `p` would land, in the columns as they would be without the held block and the
    /// gap (so the gap opening does not move it on): the column under `p` (as laid out; 0 in one), and the blocks just
    /// above and below the gap nearest `p` there.
    public (int column, UIElement? above, UIElement? below) DropAt(Point p)
    {
        int col = ColumnAt(p.X);
        double y = 0;
        UIElement? above = null;
        foreach (UIElement c in InternalChildren)
        {
            if (c == held || GetFoot(c) || c.Visibility != Visibility.Visible || Column(c) != col) continue;
            double h = c.DesiredSize.Height;
            if (p.Y < y + h / 2) return (col, above, c);
            above = c;
            y += h;
        }
        return (col, above, null);
    }
}
