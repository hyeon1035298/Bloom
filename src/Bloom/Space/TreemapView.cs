using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ui;

namespace Bloom.Space;

/// The squarified treemap (Bruls, Huizing & van Wijk) of one folder: nested blocks, each folder with
/// a title strip and its children inside, as deep as blocks stay readable. Drawn in one OnRender;
/// pointing at a block changes only the drawing on top of it.
internal sealed class TreemapView : FrameworkElement
{
    private const double Strip = 22, Pad = 2, MinSide = 4, Inset = 6, Line = 18;
    private const int MaxBlocks = 6000;
    private readonly List<(Rect r, SpaceNode n)> blocks = new();
    private readonly DrawingVisual outline = new();
    private readonly Typeface face = new(Theme.Sans, FontStyles.Normal, Theme.Regular, FontStretches.Normal);
    private readonly Typeface folderFace = new(Theme.Sans, FontStyles.Normal, Theme.Semi, FontStretches.Normal);
    private readonly HashSet<SpaceKind> kinds = new();
    private readonly HashSet<SpaceKind> shown = new();
    private SpaceNode? hover;
    private Rect hoverRect, selectedRect;
    private double pixels = 1;

    public event Action<SpaceNode?>? Hovered;
    public event Action<SpaceDir>? Opened;
    public event Action<SpaceNode, Point>? Menu;
    public event Action? KindsChanged;
    public IEnumerable<SpaceKind> Kinds => shown;
    public SpaceDir? Root { get; private set; }
    public SpaceNode? Selected { get; private set; }

    public TreemapView()
    {
        AddVisualChild(outline);
        ClipToBounds = true;
        Focusable = false;
    }

    protected override int VisualChildrenCount => 1;

    protected override Visual GetVisualChild(int index) => outline;

    public void Show(SpaceDir root, SpaceNode? selected)
    {
        Root = root;
        Selected = selected;
        Redraw();
    }

    public void Redraw() => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        blocks.Clear();
        kinds.Clear();
        selectedRect = Rect.Empty;
        pixels = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        dc.DrawRectangle(Brushes.Transparent, null, new Rect(RenderSize));
        // Level by level: spend the block budget across the whole map before going deeper.
        if (Root is not null && ActualWidth >= 20 && ActualHeight >= 20)
        {
            var queue = new Queue<(SpaceDir dir, Rect area)>();
            queue.Enqueue((Root, new Rect(RenderSize)));
            while (queue.TryDequeue(out var part) && blocks.Count < MaxBlocks)
                Lay(dc, part.dir, part.area, queue);
        }
        if (!shown.SetEquals(kinds))
        {
            shown.Clear();
            shown.UnionWith(kinds);
            // The legend belongs to the layout outside this drawing.
            Dispatcher.BeginInvoke(() => KindsChanged?.Invoke());
        }
        (hover, hoverRect) = IsMouseOver ? At(Mouse.GetPosition(this)) : (null, Rect.Empty);
        DrawHover();
        Hovered?.Invoke(hover);
    }

    /// A folder's own frame has been drawn by its parent. Queue its children where they still fit.
    private void Lay(DrawingContext dc, SpaceDir dir, Rect area, Queue<(SpaceDir, Rect)> next)
    {
        if (Volatile.Read(ref dir.Size) <= 0) return;
        var items = new List<(SpaceNode? n, double size)>();
        foreach (var c in dir.Children())
        {
            long s = Volatile.Read(ref c.Size);
            if (s > 0) items.Add((c, s));
        }
        if (dir.Hidden > 0 && dir.RestSize > 0) items.Add((null, dir.RestSize));
        items.Sort((a, b) => b.size.CompareTo(a.size));
        double sum = items.Sum(i => i.size);
        if (sum <= 0) return;
        double scale = area.Width * area.Height / sum;
        var rects = Squarify(items.Select(i => i.size * scale).ToList(), area);
        for (int i = 0; i < rects.Count && blocks.Count < MaxBlocks; i++)
        {
            if (rects[i].IsEmpty) continue;
            var r = Rect.Inflate(rects[i], -1, -1);
            if (r.Width < 1 || r.Height < 1) continue;
            var (n, _) = items[i];
            if (n is null)
            {
                Block(dc, r, Theme.P.Pane);
                if (WordsFit(r)) Label(dc, Tr($"작은 파일 {dir.Hidden:#,0}개", $"{dir.Hidden:#,0} small files"), r, Theme.P.TextDim);
                continue;
            }
            blocks.Add((r, n));
            if (n is SpaceDir d)
            {
                Block(dc, r, Theme.P.Pane, folder: true);
                bool strip = WordsFit(r);
                if (strip) Label(dc, $"{n.Name}  {Size(Volatile.Read(ref n.Size))}", r, Theme.P.TextDim, folder: true);
                var inner = Rect.Inflate(r, -Pad, -Pad);
                if (strip && !inner.IsEmpty)
                {
                    inner.Y += Strip;
                    inner.Height = Math.Max(0, inner.Height - Strip);
                }
                if (!d.Done && d.ChildCount == 0 && WordsFit(inner)) Label(dc, Tr("읽는 중…", "Scanning…"), inner, Theme.P.TextDim);
                if (inner.Width > MinSide && inner.Height > MinSide) next.Enqueue((d, inner));
            }
            else
            {
                if (n == Selected) selectedRect = r;
                var kind = SpaceKind.Of(n.Name);
                kinds.Add(kind);
                FileBlock(dc, n, r, kind.Tint(.34));
            }
        }
    }

    private static bool WordsFit(Rect r) => r.Width >= 64 && r.Height >= Strip;

    private static double Corner(Rect r, bool folder = false) =>
        Math.Min(r.Width, r.Height) < 24 ? 0 : folder ? Radii.Row.TopLeft : 4;

    private static void Block(DrawingContext dc, Rect r, Brush fill, bool folder = false)
    {
        double radius = Corner(r, folder);
        dc.DrawRoundedRectangle(fill, null, r, radius, radius);
    }

    private void FileBlock(DrawingContext dc, SpaceNode n, Rect r, Brush fill)
    {
        Block(dc, r, fill);
        if (!WordsFit(r)) return;
        Label(dc, n.Name, r, Theme.P.Text);
        if (r.Height < 44) return;
        r.Y += Line;
        Label(dc, Size(Volatile.Read(ref n.Size)), r, Theme.P.TextDim);
    }

    private void Label(DrawingContext dc, string text, Rect r, Brush color, bool folder = false)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, folder ? folderFace : face, TextSize.Aside, color, pixels)
        {
            MaxTextWidth = r.Width - Inset * 2,
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        dc.DrawText(ft, new Point(r.X + Inset, r.Y + (Strip - ft.Height) / 2));
    }

    /// Bruls' squarify: rows of blocks along the shorter side, a block joins the row while the
    /// row's worst aspect ratio does not get worse. Sizes are areas, largest first.
    private static List<Rect> Squarify(List<double> sizes, Rect area)
    {
        var result = new List<Rect>(sizes.Count);
        int i = 0;
        var free = area;
        while (i < sizes.Count && free.Width > 0 && free.Height > 0)
        {
            double side = Math.Min(free.Width, free.Height);
            int start = i;
            double rowSum = sizes[i];
            double worst = Worst(sizes, start, i + 1, rowSum, side);
            i++;
            while (i < sizes.Count)
            {
                double nextSum = rowSum + sizes[i];
                double w = Worst(sizes, start, i + 1, nextSum, side);
                if (w > worst) break;
                worst = w;
                rowSum = nextSum;
                i++;
            }
            // lay the row along the shorter side
            double thick = rowSum / side;
            bool horizontal = free.Width >= free.Height; // row stands as a column on the left
            double pos = 0;
            for (int k = start; k < i; k++)
            {
                double len = sizes[k] / thick;
                result.Add(horizontal ? new Rect(free.X, free.Y + pos, thick, len) : new Rect(free.X + pos, free.Y, len, thick));
                pos += len;
            }
            free = horizontal
                ? new Rect(free.X + thick, free.Y, Math.Max(0, free.Width - thick), free.Height)
                : new Rect(free.X, free.Y + thick, free.Width, Math.Max(0, free.Height - thick));
        }
        while (result.Count < sizes.Count) result.Add(Rect.Empty);
        return result;
    }

    private static double Worst(List<double> sizes, int from, int to, double sum, double side)
    {
        double max = 0, min = double.MaxValue;
        for (int k = from; k < to; k++)
        {
            max = Math.Max(max, sizes[k]);
            min = Math.Min(min, sizes[k]);
        }
        double s2 = side * side, sum2 = sum * sum;
        return Math.Max(s2 * max / sum2, sum2 / (s2 * min));
    }

    public static string Size(long b) => App.Engine.Size(b);

    // ── hover and clicks ────────────────────────────────────────────────────────────────────────
    /// The deepest block under the point.
    public (SpaceNode? node, Rect rect) At(Point p)
    {
        for (int i = blocks.Count - 1; i >= 0; i--)
            if (blocks[i].r.Contains(p)) return (blocks[i].n, blocks[i].r);
        return (null, Rect.Empty);
    }

    private void DrawHover()
    {
        using var dc = outline.RenderOpen();
        if (hover is { IsDir: false } && !hoverRect.IsEmpty)
            FileBlock(dc, hover, hoverRect, SpaceKind.Of(hover.Name).Tint(.5));
        else if (hover is SpaceDir && WordsFit(hoverRect))
        {
            var head = hoverRect;
            head.Height = Strip;
            Block(dc, head, Theme.P.PaneOver);
            Label(dc, $"{hover.Name}  {Size(Volatile.Read(ref hover.Size))}", head, Theme.P.TextDim, folder: true);
        }
        if (selectedRect.Width <= 2 || selectedRect.Height <= 2) return;
        double radius = Corner(selectedRect);
        dc.DrawRoundedRectangle(null, new Pen(Theme.P.Accent, 2), Rect.Inflate(selectedRect, -1, -1), radius, radius);
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        var (n, r) = At(e.GetPosition(this));
        if (n == hover && r == hoverRect) return;
        hover = n;
        hoverRect = r;
        DrawHover();
        Hovered?.Invoke(n);
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        hover = null;
        DrawHover();
        Hovered?.Invoke(null);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        var (n, _) = At(e.GetPosition(this));
        if (n is null) return;
        // a click on a folder (or a file inside one) goes one level in, towards what was clicked
        var target = n as SpaceDir ?? n.Parent;
        while (target is not null && target.Parent != Root && target != Root) target = target.Parent;
        if (target is not null && target != Root) Opened?.Invoke(target);
        else if (!n.IsDir && e.ClickCount == 2) Search.Launch.Open(n.Path);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        var p = e.GetPosition(this);
        var (n, _) = At(p);
        if (n is not null) Menu?.Invoke(n, p);
    }
}
