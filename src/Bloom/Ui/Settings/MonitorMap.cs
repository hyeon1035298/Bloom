using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloom.Ui;

/// 화면의 어디에's map (설정 > 애드온 > 작업표시줄): every monitor where it sits on the desktop, scaled to fit, each with
/// its taskbar as a bar in the accent on the edge it is on. The pointer near an edge of a monitor shows a faint bar
/// there, and a click moves that monitor's taskbar to it; a monitor with the keyboard moves it with the arrow keys. A
/// monitor without a taskbar (no `Edge`) is drawn without a bar and takes no click.
internal sealed class MonitorMap : SmoothBorder
{
    /// One monitor: its id (MonitorNames.AddonId), its names, its place on the desktop in pixels, and the edge its taskbar
    /// is on (1 top, 2 bottom, 3 left, 4 right; 0 none).
    internal sealed record Screen(string Id, string Name, bool Primary, Rect Bounds, int Edge);

    /// A monitor's taskbar moved to an edge (`keyboard`: by an arrow key).
    public event Action<Screen, int, bool>? Moved;

    /// Escape on a monitor with the keyboard: the keyboard goes back to the page's lines.
    public event Action? Escaped;

    private const double Area = 300, Pad = 20, Gap = 3, Thick = 7, Inset = 4;

    private readonly List<(Screen screen, SmoothBorder tile)> tiles = new();
    private readonly Dictionary<string, Action<int>> hovers = new();
    private readonly Canvas canvas = new();
    private readonly string? focus;

    /// The monitor the left button went down on, for the release to count only there.
    private SmoothBorder? down;

    /// `focus`: the id of the monitor to give the keyboard once shown (the one an arrow key just moved, the page built
    /// again under it).
    public MonitorMap(IReadOnlyList<Screen> screens, string? focus)
    {
        this.focus = focus;
        Height = Area;
        CornerRadius = new CornerRadius(8);
        Background = Theme.P.Well;
        Margin = new Thickness(0, 12, 0, 0);
        ClipToBounds = true;
        Child = canvas;
        // in the order of the desktop, which is the Tab order and the first monitor the keyboard goes to
        foreach (var s in ByPlace(screens)) tiles.Add((s, Tile(s)));
        SizeChanged += (_, _) => Lay();
        Loaded += (_, _) =>
        {
            if (focus is null || tiles.FirstOrDefault(t => t.screen.Id == focus).tile is not { } tile) return;
            Dispatcher.BeginInvoke(() => Keyboard.Focus(tile), DispatcherPriority.Input);
        };
    }

    /// The monitors in rows, as the desktop reads: those whose vertical ranges overlap share a row (a few pixels of offset
    /// between side-by-side screens do not matter), the rows top to bottom and each row left to right.
    internal static List<Screen> ByPlace(IEnumerable<Screen> screens)
    {
        var rows = new List<(double bottom, List<Screen> members)>();
        foreach (var s in screens.OrderBy(s => s.Bounds.Top))
        {
            if (rows.Count > 0 && s.Bounds.Top < rows[^1].bottom) rows[^1] = (Math.Max(rows[^1].bottom, s.Bounds.Bottom), rows[^1].members);
            else rows.Add((s.Bounds.Bottom, new List<Screen>()));
            rows[^1].members.Add(s);
        }
        return rows.SelectMany(r => r.members.OrderBy(s => s.Bounds.Left)).ToList();
    }

    /// The first monitor with a taskbar takes the keyboard (←→ on the map's line).
    public void FocusFirst()
    {
        if (tiles.FirstOrDefault(t => t.screen.Edge > 0).tile is { } tile) Keyboard.Focus(tile);
    }

    /// The monitors scaled into the area as one, centred.
    private void Lay()
    {
        double w = ActualWidth, h = ActualHeight;
        if (tiles.Count == 0 || w <= 0 || h <= 0) return;
        double left = tiles.Min(t => t.screen.Bounds.Left), top = tiles.Min(t => t.screen.Bounds.Top);
        double right = tiles.Max(t => t.screen.Bounds.Right), bottom = tiles.Max(t => t.screen.Bounds.Bottom);
        double k = Math.Min((w - 2 * Pad) / Math.Max(1, right - left), (h - 2 * Pad) / Math.Max(1, bottom - top));
        double x0 = (w - (right - left) * k) / 2, y0 = (h - (bottom - top) * k) / 2;
        foreach (var (s, tile) in tiles)
        {
            // inside its own share of the area, however small, so no two monitors overlap
            double tw = Math.Max(0, s.Bounds.Width * k - 2 * Gap), th = Math.Max(0, s.Bounds.Height * k - 2 * Gap);
            tile.Width = Math.Round(tw);
            tile.Height = Math.Round(th);
            Canvas.SetLeft(tile, Math.Round(x0 + (s.Bounds.Left - left) * k + Gap));
            Canvas.SetTop(tile, Math.Round(y0 + (s.Bounds.Top - top) * k + Gap));
        }
    }

    private SmoothBorder Tile(Screen s)
    {
        var text = Theme.P.Text.Color;
        var grid = new Grid();
        var names = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) };
        var name = Theme.T(s.Name, 12, Theme.P.TextDim, Theme.Medium);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        names.Children.Add(name);
        if (s.Primary)
        {
            var main = Theme.T(Tr("주 모니터", "Primary monitor"), 11, Theme.P.TextFaint);
            main.HorizontalAlignment = HorizontalAlignment.Center;
            main.Margin = new Thickness(0, 2, 0, 0);
            names.Children.Add(main);
        }
        grid.Children.Add(names);
        var ghost = new SmoothBorder { CornerRadius = new CornerRadius(Thick / 2), Background = new SolidColorBrush(Color.FromArgb(0x38, text.R, text.G, text.B)), Visibility = Visibility.Collapsed, IsHitTestVisible = false };
        grid.Children.Add(ghost);
        var tile = new SmoothBorder
        {
            CornerRadius = new CornerRadius(6),
            BorderThickness = new Thickness(1.5),
            BorderBrush = new SolidColorBrush(Color.FromArgb(0x6B, text.R, text.G, text.B)),
            Background = new SolidColorBrush(Color.FromArgb(0x0D, text.R, text.G, text.B)),
            Child = grid,
            ToolTip = s.Name,
        };
        if (s.Edge > 0)
        {
            var bar = new SmoothBorder { CornerRadius = new CornerRadius(Thick / 2), Background = Theme.P.Accent, IsHitTestVisible = false };
            grid.Children.Add(bar);
            tile.SizeChanged += (_, _) => Put(bar, s.Edge, tile);
        }
        canvas.Children.Add(tile);
        if (s.Edge == 0) return tile;

        // pointed at: the edge the pointer is near shows where a click puts the taskbar
        int Near(Point p)
        {
            double w = Math.Max(1, tile.ActualWidth), h = Math.Max(1, tile.ActualHeight);
            var d = new[] { (edge: 1, at: p.Y / h), (edge: 2, at: (h - p.Y) / h), (edge: 3, at: p.X / w), (edge: 4, at: (w - p.X) / w) };
            var near = d.MinBy(x => x.at);
            return near.at < 0.36 ? near.edge : 0;
        }
        void Hover(int edge)
        {
            tile.Cursor = edge > 0 && edge != s.Edge ? Cursors.Hand : null;
            if (edge == 0 || edge == s.Edge)
            {
                ghost.Visibility = Visibility.Collapsed;
                return;
            }
            Put(ghost, edge, tile);
            ghost.Visibility = Visibility.Visible;
        }
        hovers[s.Id] = Hover;
        tile.MouseMove += (_, e) => Hover(Near(e.GetPosition(tile)));
        tile.MouseLeave += (_, _) =>
        {
            Hover(0);
            down = null;
        };
        tile.MouseLeftButtonDown += (_, _) => down = tile;
        tile.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            bool mine = down == tile; // not a press that started elsewhere and was let go here
            down = null;
            if (!mine) return;
            int edge = Near(e.GetPosition(tile));
            if (edge > 0 && edge != s.Edge) Moved?.Invoke(s, edge, false);
        };
        // the keyboard: a Tab stop with the page's ring, the arrows move the taskbar (SettingsView.HandleKey hands them
        // to the focused element's own key reader); held with Ctrl they are the page's (its pages), except ← and →, which the
        // page would give to the line it is on and so move the keyboard away from the map; Escape leaves the map
        TutorialParts.TabStop(tile, new CornerRadius(8));
        tile.Tag = (Func<Key, bool>)(key =>
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0) return key is Key.Left or Key.Right;
            if (key == Key.Escape)
            {
                Escaped?.Invoke();
                return true;
            }
            int edge = key switch { Key.Up => 1, Key.Down => 2, Key.Left => 3, Key.Right => 4, _ => 0 };
            if (edge == 0) return false;
            if (edge != s.Edge) Moved?.Invoke(s, edge, true);
            return true;
        });
        return tile;
    }

    /// QA: the pointer near `edge` of monitor `id` (0: away), as a mouse there shows it.
    internal void HoverForQa(string id, int edge) => hovers[id](edge);

    /// QA: where monitor `id` is drawn, in the map's DIPs.
    internal Rect TileForQa(string id)
    {
        var tile = tiles.First(t => t.screen.Id == id).tile;
        return new Rect(Canvas.GetLeft(tile), Canvas.GetTop(tile), tile.Width, tile.Height);
    }

    /// A bar along `edge` of the tile, inset from it and centred along it, half the tile's shorter side long.
    private static void Put(FrameworkElement bar, int edge, FrameworkElement tile)
    {
        double len = Math.Max(12, Math.Round(Math.Min(tile.ActualWidth, tile.ActualHeight) * 0.5));
        bool side = edge is 3 or 4;
        bar.Width = side ? Thick : len;
        bar.Height = side ? len : Thick;
        bar.HorizontalAlignment = edge switch { 3 => HorizontalAlignment.Left, 4 => HorizontalAlignment.Right, _ => HorizontalAlignment.Center };
        bar.VerticalAlignment = edge switch { 1 => VerticalAlignment.Top, 2 => VerticalAlignment.Bottom, _ => VerticalAlignment.Center };
        bar.Margin = new Thickness(Inset);
    }
}
