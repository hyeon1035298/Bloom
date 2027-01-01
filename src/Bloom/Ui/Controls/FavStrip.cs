using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The favorites, the most opened apps, or both beside each other (HomeJoin) as icons with their names. Its cells are
/// counted through both groups. The favorites are ordered by a drag, and one of the other apps dragged among them
/// becomes a favorite.
internal sealed class FavStrip : ScrollViewer
{
    public readonly List<ResultItem> Items;
    private readonly List<(SmoothBorder tile, SmoothBorder plane, TextBlock label)> tiles = new();
    private readonly List<(string Key, int From, int Count)> groups = new();
    private int selected = -1;
    private int hovered = -1;
    internal bool PointToSelect { get; set; }
    internal int Pointed => tiles.FindIndex(t => t.tile.IsMouseOver);
    private int lit = -1; // the cell whose tile and words are lit for the plane under them (SelectedTone)
    public Action<int>? Clicked, RightClicked;

    /// Dragged with the mouse: the cell, and the id of the favorite it goes before (null: after the last).
    public Action<int, string?>? Reordered;

    /// A press is over, let go or lost; what it does (Clicked, Reordered) comes after this.
    public Action? LetGo;

    /// The mouse button is down on a cell: shown again or drawn anew now, the strip would forget what was pressed.
    public bool Pressed => pressAt >= 0;

    /// A cell: its height; its icon's and name's places from its top, the name's line and its widest; half the gap to the
    /// next one. `OverTwo`: a small icon over a name of two lines, which else touches the edge of its plane.
    private const double NameLine = 16, LabelSide = 3, OverTwo = 36, Small = 40, Large = 56, WithLarge = 92;
    private const double LeastCell = 80, UsualCell = 104, LeastLine = 72;
    private readonly double seat = Icons.FavTile, labelWidth = 88;
    private readonly bool symbols;
    private readonly double[]? lineTops;
    private readonly int across;
    private readonly double cellWide, cellHeight = 92, iconTop = 9, nameTop = 58, nameSize = 12, cellGap = 1;

    /// From the plate's side to the first cell, and over and under the cells in the block's box, whose plate goes a little
    /// further (HomePlate.Past).
    private const double PlateSide = 8, PlateEnds = PlateSide - HomePlate.Past;

    /// How much over and under a chosen cell comes into view with it.
    private const double Around = 20;

    /// How far a press moves before it is a drag.
    private const double DragFrom = 6;

    /// The line where a dragged one would land: its width, and how much shorter than a cell it is at each end.
    private const double MarkerWide = 3, MarkerEnds = 10;

    private readonly Panel row;
    private readonly Grid stage;
    private readonly Rectangle marker = new() { Width = MarkerWide, RadiusX = MarkerWide / 2, RadiusY = MarkerWide / 2, Visibility = Visibility.Collapsed, IsHitTestVisible = false };
    private int pressAt = -1, dropAt = -1; // the cell pressed, and the one it would go before (-1: it stays)
    private Point pressPoint;
    private bool dragging;
    private bool choosing; // a chosen cell is on its way into this view (Select)

    /// How much wider than high a cell is at best, with an icon and its name under it.
    private const double CellShape = 1.25;

    /// How far the plane of a chosen cell goes past the longest name and past what is in it, up to all of the cell: it lies
    /// round an icon and its name, not over the room between two of them.
    private const double PlanePast = 12;
    private readonly double planeWide;

    /// How many cells stand beside each other, and in how many lines: with as many as there is room for, those whose cells
    /// come nearest to CellShape. A place higher than the icons need so gets larger ones, not fewer beside each other.
    internal static (int Across, int Lines) Field(double width, double height, int count)
    {
        (width, height) = (width - 2 * PlateSide, height - 2 * PlateSide);
        int widest = Math.Max(1, (int)(width / LeastCell)), most = Math.Clamp((int)(height / LeastLine), 1, Math.Max(1, count));
        return Enumerable.Range(1, most)
            .Select(lines => (Across: Math.Clamp((count + lines - 1) / lines, 1, widest), Lines: lines))
            .OrderByDescending(f => Math.Min(count, f.Across * f.Lines))
            .ThenBy(f => Math.Abs(Math.Log(width / f.Across / (height / f.Lines) / CellShape)))
            .First();
    }

    public static void Bind(Section s, Launcher launcher)
    {
        s.Size = width => SizeOf(width, s.Items.Count);
        s.Lay = at => HomeBody.Filling(launcher.MakeStrip(s, at));
    }

    /// As high as `count` icons need: usually all of them with the cells close together, at the most each line with large ones.
    internal static HomeSpec SizeOf(double width, int count)
    {
        const int lowest = 2, usual = 4, highest = 9;
        int often = Math.Min(usual, Rows(LeastCell, LeastLine));
        return HomeSpec.Between(lowest, Math.Clamp(Rows(UsualCell, WithLarge), often, highest), often, LeastCell, 2);

        int Rows(double cell, double high)
        {
            int beside = Math.Max(1, (int)((width - 2 * PlateSide) / cell)), lines = Math.Max(1, (count + beside - 1) / beside);
            return Math.Max(lowest, (int)Math.Ceiling((lines * high + 2 * PlateSide + HomeGrid.Gap) / HomeGrid.Module) - 1);
        }
    }

    /// Each line makes room for its longest name. Its icons always stand level, even where just one name wraps.
    public FavStrip(List<ResultItem> items, IReadOnlyList<string>? keys = null, int cut = 0, HomeSpot? place = null)
    {
        if (place is { } at)
        {
            double high = HomeGrid.High(at.Rows + 1), within = at.Wide - 2 * PlateSide;
            var field = Field(at.Wide, high, items.Count);
            across = field.Across;
            cellWide = within / across;
            // more than fit: the lines go on past the plate's side, where half a cell is still in sight to tell so
            if (items.Count > across * field.Lines)
                (across, cellWide) = ((items.Count + field.Lines - 1) / field.Lines, within / Math.Max(1, across - 0.5));
            cellHeight = (high - 2 * PlateSide) / field.Lines;
            labelWidth = Math.Max(1, cellWide - 2 * LabelSide);
            double[] names = [.. Enumerable.Range(0, field.Lines).Select(line => items.Skip(line * across).Take(across).Select(item => TextWidth.Of(item.Title, nameSize, Theme.Regular)).DefaultIfEmpty().Max())];
            double longest = names.Max();
            // A tool strip needs no second tile under every symbol. Keep a common baseline and
            // the full-size pictures for a mixed strip containing applications, folders or files.
            symbols = items.TrueForAll(i => FolderKids(i) is null && i.Icon is
            { ShellPath: null, Ai: null, Fill: null, Text: null, Area: null, Mono: null, Glyph: not '\0' });
            seat = symbols ? cellHeight >= WithLarge ? 30 : 24
                : cellHeight >= WithLarge ? Large : longest > labelWidth ? OverTwo : Small;
            lineTops = [.. names.Select(name => (cellHeight - seat - (seat == Large ? 6 : 4) - NameLine * (name > labelWidth ? 2 : 1)) / 2)];
            planeWide = Math.Min(cellWide - 2 * cellGap, Math.Max(longest + 2 * PlanePast, cellHeight));
        }
        Items = items;
        marker.Height = cellHeight - 2 * MarkerEnds;
        HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden;
        VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
        Focusable = false;
        double side = HomePlate.Beside + PlateSide;
        Margin = new Thickness(side, PlateEnds, side, PlateEnds);
        keys ??= [Home.FavoritesKey];
        if (keys.Count > 1) groups.AddRange([(keys[0], 0, cut), (keys[1], cut, items.Count - cut)]);
        else groups.Add((keys[0], 0, items.Count));
        void Fill(Panel cells, (string Key, int From, int Count) g)
        {
            for (int i = 0; i < g.Count; i++) cells.Children.Add(Cell(items[g.From + i], g.From + i, g.Key == Home.FavoritesKey ? i + 1 : 0));
        }
        if (place is { } spot)
        {
            Margin = new Thickness(PlateSide, PlateSide + (int)spot.Head * HomeGrid.Module, PlateSide, PlateSide);
            row = new UniformGrid
            {
                Columns = across,
                Rows = lineTops!.Length,
                Width = across * cellWide,
                Height = lineTops.Length * cellHeight,
            };
            foreach (var group in groups) Fill(row, group);
        }
        else
            row = new StripRow(groups.ConvertAll(g =>
            {
                var cells = new StripCells(cellHeight);
                Fill(cells, g);
                return (g.Key, cells);
            }));
        // the drop line floats over the row (no layout shift while dragging)
        var layer = new Canvas { IsHitTestVisible = false };
        layer.Children.Add(marker);
        stage = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
        stage.Children.Add(row);
        stage.Children.Add(layer);
        Content = stage;
        MouseMove += (_, e) =>
        {
            if (e.LeftButton == MouseButtonState.Pressed) Drag(e.GetPosition(row));
        };
        MouseLeftButtonUp += (_, e) => Release(e.GetPosition(row));
        LostMouseCapture += (_, _) => EndDrag();
        // what is brought into this view is asked for on in what the strip stands in, which is to stay for a chosen cell
        RequestBringIntoView += (_, e) =>
        {
            if (!choosing || e.TargetObject != this) return;
            choosing = false;
            e.Handled = true;
        };
    }

    // An ordinary wheel turn belongs to the page, even at its end. Do not let
    // ScrollViewer consume it on a strip with no vertical scrolling of its own.
    protected override void OnMouseWheel(MouseWheelEventArgs e)
    {
        if (ScrollableWidth <= 0 || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Shift)) return;
        if (Keyboard.Modifiers == ModifierKeys.None)
            for (var parent = VisualTreeHelper.GetParent(this); parent is not null; parent = VisualTreeHelper.GetParent(parent))
                if (parent is ScrollViewer { ScrollableHeight: > 0, VerticalScrollBarVisibility: not ScrollBarVisibility.Disabled }) return;
        e.Handled = true;
        ScrollGlide.Wheel(this, e.Delta, across: true);
    }

    /// The cell of `item`, the `at`th of the strip. `number`: its place among the favorites, from 1, whose first nine have
    /// a key each; 0: none of them.
    private SmoothBorder Cell(ResultItem item, int at, int number)
    {
        var g = new Grid();
        double top = lineTops is null ? iconTop : lineTops[at / across];
        double words = lineTops is null ? nameTop : top + seat + (seat == Large ? 6 : 4);
        double sign = seat == Large ? 32 : 24;
        SmoothBorder? plane = null;
        if (lineTops is not null)
            g.Children.Add(plane = new SmoothBorder { Width = planeWide, Height = Math.Min(cellHeight, cellHeight - 2 * (top - PlanePast)), CornerRadius = Radii.Row, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center });
        var icon = FolderKids(item) is { } kids ? FolderIcon(kids, seat) : lineTops is null ? Icons.OnStrip(item.Icon)
            : symbols ? BareIcon.Boxed(item.Icon, seat, cellHeight >= WithLarge ? 19 : 16, Theme.P.TextDim)
            : Icons.OnTile(BareIcon.Boxed(item.Icon, sign, sign, Theme.P.TileOff), seat);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        g.Children.Add(icon);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, top, 0, 0);
        // the name on up to two lines ("Bloom Space Cleaner")
        var label = Theme.T(Hangul.KeepWords(item.Title), nameSize, Theme.P.TextDim);
        label.HorizontalAlignment = HorizontalAlignment.Center;
        label.VerticalAlignment = VerticalAlignment.Top;
        label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        label.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        label.LineHeight = NameLine;
        label.MaxHeight = NameLine * 2;
        label.MaxWidth = labelWidth;
        label.Margin = new Thickness(cellGap, words, cellGap, Math.Min(0, cellHeight - words - NameLine * 2));
        g.Children.Add(label);
        var tile = new InvokeBorder(() => Clicked?.Invoke(at))
        {
            Height = cellHeight,
            CornerRadius = Radii.Row,
            Margin = new Thickness(cellGap, 0, cellGap, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = g,
            ToolTip = number is > 0 and <= 9 ? $"{item.Title}, Ctrl+{number}" : item.Title,
        };
        AutomationProperties.SetName(tile, item.Title);
        ButtonPress.On(tile, over =>
        {
            if (PointToSelect) return;
            hovered = over ? at : -1;
            Paint();
        }, icon, plane: plane);
        // press: a click, or the start of a drag once the mouse moves (the strip takes the mouse till release)
        tile.MouseLeftButtonDown += (_, e) =>
        {
            pressAt = at;
            pressPoint = e.GetPosition(row);
            CaptureMouse();
            e.Handled = true;
        };
        tile.MouseRightButtonUp += (_, e) =>
        {
            RightClicked?.Invoke(at);
            e.Handled = true;
        };
        tiles.Add((tile, plane ?? tile, label));
        return new SmoothBorder { Child = tile, Background = Brushes.Transparent };
    }

    /// The cells lie by the width there is before they are measured: how high the strip is follows from it.
    protected override Size MeasureOverride(Size constraint)
    {
        if (row is StripRow strip) stage.Width = strip.WidthIn(Math.Max(0, constraint.Width));
        return base.MeasureOverride(constraint);
    }

    /// A favorites folder's own items when its tile shows them (FolderIcon), else null.
    public static List<ResultItem>? FolderKids(ResultItem item) => item.Kind == ItemKind.Group && item.Data is List<ResultItem> kids ? kids : null;

    /// The items a folder's tile shows (FolderIcon; none: the folder glyph).
    public static IEnumerable<ResultItem> FolderShown(List<ResultItem> kids) => kids.Take(4);

    /// A favorites folder: up to four of its icons, small, on one tile (an empty one shows the folder glyph).
    private static FrameworkElement FolderIcon(List<ResultItem> kids, double size)
    {
        if (kids.Count == 0) return Icons.OnTile(IconSpec.Of(G.Folder), size);
        var grid = new UniformGrid { Rows = 2, Columns = 2, Width = FolderInner, Height = FolderInner, VerticalAlignment = VerticalAlignment.Center };
        foreach (var k in FolderShown(kids))
        {
            var ic = Icons.Build(k.Icon, FolderKid);
            ic.HorizontalAlignment = HorizontalAlignment.Center;
            ic.VerticalAlignment = VerticalAlignment.Center;
            grid.Children.Add(ic);
        }
        return Icons.OnTile(grid, size);
    }

    /// The two by two icons on a folder's tile: the square they share, and each one's size.
    private const double FolderInner = 30, FolderKid = 13;

    /// Where the favorites are among the cells; none: an empty range at the start.
    private (int From, int End) FavoriteCells => groups.Find(g => g.Key == Home.FavoritesKey) is { Count: > 0 } g ? (g.From, g.From + g.Count) : default;

    /// The first favorite's cell, or -1 on a strip without them.
    public int FirstFavorite => FavoriteCells is var (from, end) && end > from ? from : -1;

    public ResultItem? FavoriteAt(int i)
    {
        var (from, end) = FavoriteCells;
        return i >= 0 && i < end - from ? Items[from + i] : null;
    }

    /// The block cell `i` is of.
    public string KeyOf(int i) => groups.FindLast(g => i >= g.From).Key;

    /// Where cell `i` stands in the row, whatever a drag has done to what is in it.
    private Rect PlaceOf(int i)
    {
        var cell = (SmoothBorder)tiles[i].tile.Parent;
        return new Rect(cell.TranslatePoint(default, row), cell.RenderSize);
    }

    private void Drag(Point p)
    {
        if (pressAt < 0) return;
        var (from, end) = FavoriteCells;
        if (!dragging)
        {
            if (Math.Abs(p.X - pressPoint.X) < DragFrom && Math.Abs(p.Y - pressPoint.Y) < DragFrom) return;
            if (end == from)
            {
                EndDrag(); // nothing to drag it to, and no click either
                return;
            }
            dragging = true;
            var (t, plane, _) = tiles[pressAt];
            plane.PressLook?.Release();
            t.Opacity = 0.85;
            plane.Background = Theme.P.Selected;
            Panel.SetZIndex((UIElement)t.Parent, 1);
            t.RenderTransform = new TranslateTransform();
            marker.Fill = Theme.P.Mark;
        }
        var move = (TranslateTransform)tiles[pressAt].tile.RenderTransform;
        // up and down only where there is another line to go to
        (move.X, move.Y) = (p.X - pressPoint.X, PlaceOf(0).Bottom < row.ActualHeight - 1 ? p.Y - pressPoint.Y : 0);
        bool own = pressAt >= from && pressAt < end;
        dropAt = own || Enumerable.Range(from, end - from).Any(i => PlaceOf(i).Contains(p)) ? DropAt(p, from, end) : -1;
        if (own && (dropAt == pressAt || dropAt == pressAt + 1)) dropAt = -1; // where it is
        marker.Visibility = dropAt < 0 ? Visibility.Collapsed : Visibility.Visible;
        if (dropAt < 0) return;
        // before the cell it goes before, or at the end of the line it was brought to
        bool after = dropAt == end || dropAt > from && PlaceOf(dropAt).Top > NearestLine(p, from, end) + 1;
        var beside = PlaceOf(after ? dropAt - 1 : dropAt);
        Canvas.SetLeft(marker, Math.Max(0, (after ? beside.Right : beside.Left) - MarkerWide / 2));
        Canvas.SetTop(marker, beside.Top + MarkerEnds);
    }

    /// The favorite one at `p` goes before: the first on the nearest line whose middle is right of it (the dragged one
    /// counts where it was), or the first of the next line.
    private int DropAt(Point p, int from, int end)
    {
        double top = NearestLine(p, from, end);
        int last = from;
        for (int i = from; i < end; i++)
        {
            var at = PlaceOf(i);
            if (Math.Abs(at.Top - top) > 1) continue;
            if (p.X < at.Left + at.Width / 2) return i;
            last = i;
        }
        return last + 1;
    }

    /// The top of the favorites' line nearest to `p`.
    private double NearestLine(Point p, int from, int end) =>
        Enumerable.Range(from, end - from).Select(PlaceOf).MinBy(r => Math.Abs(r.Top + r.Height / 2 - p.Y)).Top;

    /// QA: tile `from` pressed and moved `dx` to the right; with `drop`, released there.
    public void DragForQa(int from, double dx, bool drop)
    {
        if (!(dragging && pressAt == from))
        {
            var at = PlaceOf(from);
            pressAt = from;
            pressPoint = new Point(at.X + at.Width / 2, at.Y + 30);
        }
        var to = new Point(pressPoint.X + dx, pressPoint.Y);
        Drag(to);
        if (drop) Release(to);
    }

    /// Tests: what holds cell `i`.
    public SmoothBorder CellForQa(int i) => (SmoothBorder)tiles[i].tile.Parent;

    private void Release(Point p)
    {
        int from = pressAt, to = dropAt;
        bool wasDrag = dragging;
        if (IsMouseCaptured) ReleaseMouseCapture(); // → EndDrag
        EndDrag();
        if (from < 0) return;
        if (!wasDrag)
        {
            if (from < tiles.Count && PlaceOf(from).Contains(p)) Clicked?.Invoke(from);
            return;
        }
        if (to >= 0) Reordered?.Invoke(from, to < FavoriteCells.End ? Items[to].Id : null);
    }

    private void EndDrag()
    {
        bool pressed = Pressed;
        if (pressed && pressAt < tiles.Count) tiles[pressAt].plane.PressLook?.Release();
        if (dragging && pressed && pressAt < tiles.Count)
        {
            var t = tiles[pressAt].tile;
            t.RenderTransform = Transform.Identity;
            t.Opacity = 1;
            Panel.SetZIndex((UIElement)t.Parent, 0);
        }
        dragging = false;
        pressAt = -1;
        dropAt = -1;
        marker.Visibility = Visibility.Collapsed;
        Paint();
        if (pressed) LetGo?.Invoke();
    }

    /// Shown again as it was (the launcher's kept home): nothing hovered, selected or half dragged from before. `fresh`
    /// are this opening's items, shown alike, in their place (the list the strip's handlers hold is the same one).
    /// Already on screen, replace only the actions; do not disturb a selection made since the opening.
    public void Reuse(List<ResultItem> fresh, bool live = false)
    {
        if (!ReferenceEquals(fresh, Items))
        {
            Items.Clear();
            Items.AddRange(fresh.Take(tiles.Count));
        }
        if (live) return;
        hovered = selected = -1;
        EndDrag();
    }

    /// The cell on the next line up (`dy` -1) or down (1) from cell `i`, the nearest to over or under it; -1: there is
    /// none.
    public int NextLine(int i, int dy)
    {
        if (i < 0 || i >= tiles.Count) return -1;
        var at = PlaceOf(i);
        int[] beyond = [.. Enumerable.Range(0, tiles.Count).Where(k => (PlaceOf(k).Top - at.Top) * dy > 1)];
        return beyond.Length == 0 ? -1 : beyond.MinBy(k => (Math.Round(Math.Abs(PlaceOf(k).Top - at.Top)), Math.Abs(PlaceOf(k).Left - at.Left)));
    }

    /// Whether the mouse at `p` of the strip is on one of the favorites' cells, not where one scrolled out of the strip
    /// would be: that is over the block beside it.
    public bool OnFavorite(Point p) => new Rect(RenderSize).Contains(p) && FavoriteCells is var (from, end)
        && Enumerable.Range(from, end - from).Any(i => new Rect(tiles[i].tile.TranslatePoint(default, this), tiles[i].tile.RenderSize).Contains(p));

    /// The cell that is or was last chosen, to come back to.
    public int Last { get; private set; }

    /// In a short last row the edit tools can stand beside its last icon, clear of the names below it.
    public Rect LastGap()
    {
        const double clear = 4;
        if (lineTops is not { Length: > 1 } || tiles.Count == 0 || tiles.Count % across == 0 || ScrollableWidth > 0) return Rect.Empty;
        var (tile, _, label) = tiles[^1];
        var start = tile.TranslatePoint(new Point((tile.ActualWidth + seat) / 2 + clear, lineTops[^1]), this);
        double bottom = label.TranslatePoint(default, this).Y - clear;
        return new Rect(start.X, start.Y, Math.Max(0, ActualWidth - start.X), Math.Max(0, bottom - start.Y));
    }

    /// The label can fall under the footer even where the icon is still visible. Compare the final scroll position,
    /// not the picture still gliding to it.
    public bool LabelBelow(ScrollViewer view)
    {
        if (selected < 0 || selected >= tiles.Count || view.Content is not FrameworkElement content) return false;
        var label = tiles[selected].label;
        return label.ActualHeight > 0 && label.IsDescendantOf(content)
            && label.TranslatePoint(new Point(0, label.ActualHeight), content).Y > view.VerticalOffset + view.ViewportHeight;
    }

    /// -1 = none (the selection is in the list below). The cell comes into the strip's own view and no further: a home that
    /// opens or is drawn anew stays where it is scrolled to, wherever on it the strip is.
    public void Select(int i)
    {
        selected = i;
        if (i >= 0) Last = i;
        Paint();
        if (i < 0 || i >= tiles.Count) return;
        choosing = true;
        tiles[i].tile.BringIntoView();
    }

    /// The strip brought into sight in what it stands in, with the edge of its plate; of one higher than the `room` there,
    /// the chosen cell's line.
    public void Bring(double room)
    {
        double from = -Around, high = ActualHeight + 2 * Around;
        if (high > room && selected >= 0) (from, high) = (tiles[selected].tile.TranslatePoint(default, this).Y - Around, cellHeight + 2 * Around);
        bool was = choosing;
        choosing = false;
        BringIntoView(new Rect(0, from, ActualWidth, high));
        choosing = was;
    }

    private void Paint()
    {
        for (int k = 0; k < tiles.Count; k++)
        {
            var (_, plane, label) = tiles[k];
            plane.Background = k == selected ? Theme.P.Selected : k == hovered ? Theme.P.Hover : Brushes.Transparent;
            plane.ChoiceOutline = k == selected;
            label.Foreground = k == selected ? Theme.P.Text : Theme.P.TextDim;
        }
        if (lit == selected) return;
        if (lit >= 0 && lit < tiles.Count) SelectedTone.Set(tiles[lit].tile, false);
        lit = selected;
        if (lit >= 0 && lit < tiles.Count) SelectedTone.Set(tiles[lit].tile, true);
    }
}
