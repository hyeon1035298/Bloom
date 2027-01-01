using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// The tiles of 홈 편집's drawer side by side. Where they are more than it is wide, the wheel turns them and so does a drag
/// along the row; a drag out of it is the tile's own, which goes along with the pointer (Launcher.WireCard). Upright, on
/// 홈 편집's panel, they stand two and two and it scrolls as any list does.
internal sealed class DrawerRow : ScrollViewer
{
    /// Over the cards, inside the row, which would cut off the ring round the one with the keyboard.
    public const double Above = 4;

    private const int Across = 2; // upright

    private readonly bool upright;
    private readonly WrapPanel line = new();
    private readonly List<DrawerTile> tiles = [];
    private Point from; // pressed here
    private double fromOffset;
    private bool pressed, turning;

    /// `side`: from its ends to the first and the last card.
    public DrawerRow(double side, bool upright = false)
    {
        this.upright = upright;
        line.Orientation = upright ? Orientation.Horizontal : Orientation.Vertical;
        HorizontalScrollBarVisibility = upright ? ScrollBarVisibility.Disabled : ScrollBarVisibility.Hidden;
        VerticalScrollBarVisibility = upright ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
        if (upright) (Template, PanningMode) = (Launcher.ThinScroll(), PanningMode.VerticalOnly);
        Focusable = false;
        line.Margin = new Thickness(side - DrawerTile.Gap / 2, Above, side - DrawerTile.Gap / 2, 0);
        Content = line;
        SizeChanged += (_, _) => Fit();
        ScrollChanged += (_, _) => Turned?.Invoke();
        AddHandler(PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(Release), handledEventsToo: true);
    }

    public IReadOnlyList<DrawerTile> Tiles => tiles;

    /// Other tiles are in sight.
    public event Action? Turned;

    private bool compact;
    private int Rows => !compact && tiles.Count > 1 && !tiles[0].IsHome ? 2 : 1;

    // The floating drawer must leave a real landing area above it, including the gap
    // a tile has to cross before previews begin. Never cover the whole short home.
    public void FitHeight(double room)
    {
        if (upright || room <= 0) return;
        bool single = room < 2 * DrawerTile.Row + 168;
        if (single == compact) return;
        int first = Focused is >= 0 and var active ? active : FirstInSight;
        compact = single;
        Fit();
        if (tiles.Count > 0 && !tiles[0].IsHome) ScrollToHorizontalOffset(first / Rows * DrawerTile.Least);
    }

    /// Those in sight, from the left, or from the top.
    public IEnumerable<DrawerTile> InSight
    {
        get
        {
            if (upright)
            {
                double y = Above - VerticalOffset;
                for (int i = 0; i < tiles.Count; i++)
                {
                    if (y < ActualHeight && y + line.ItemHeight > 0) yield return tiles[i];
                    if (i % Across == Across - 1) y += line.ItemHeight;
                }
                yield break;
            }
            double x = line.Margin.Left - HorizontalOffset;
            for (int i = 0; i < tiles.Count; i++)
            {
                var t = tiles[i];
                if (x < ActualWidth && x + t.Width > 0) yield return t;
                if (i % Rows == Rows - 1) x += t.Width;
            }
        }
    }

    /// The first tile whose card is in sight whole.
    public int FirstInSight => upright ? tiles.Count == 0 ? 0 : Across * Math.Max(0, (int)Math.Ceiling((VerticalOffset - Above) / line.ItemHeight)) : Rows * Math.Max(0, (int)Math.Ceiling((HorizontalOffset - line.Margin.Left) / (tiles.Count > 0 ? tiles[0].Width : 1)));

    /// The tile the keyboard is on (-1: none).
    public int Focused => tiles.FindIndex(t => t.IsKeyboardFocusWithin);

    /// `now` in the place of the tiles so far; those that stay are not touched. The keyboard, on a tile that goes, goes to
    /// the one that takes its place; false: there is none.
    public bool Set(IReadOnlyList<DrawerTile> now)
    {
        if (tiles.SequenceEqual(now)) return true;
        int at = Focused;
        foreach (var gone in tiles.Except(now).ToList()) line.Children.Remove(gone);
        for (int i = 0; i < now.Count; i++)
        {
            if (i < line.Children.Count && line.Children[i] == now[i]) continue;
            line.Children.Remove(now[i]);
            line.Children.Insert(i, now[i]);
        }
        tiles.Clear();
        tiles.AddRange(now);
        Fit();
        return at < 0 || Focused >= 0 || Focus(at);
    }

    /// The keyboard to tile `at`, or the last one before it.
    public bool Focus(int at) => tiles.Count > 0 && tiles[Math.Clamp(at, 0, tiles.Count - 1)].TakeFocus();

    /// The keyboard from its tile to the next one that way (an arrow, Home or End); false: ↑ from the first line, out of it.
    public bool Walk(Key key)
    {
        if (Focused is not (>= 0 and var at)) return true;
        int last = tiles.Count - 1, high = Rows;
        int? to = key switch
        {
            Key.Home => 0,
            Key.End => last,
            Key.Up when upright => at < Across ? null : at - Across,
            Key.Down when upright => at / Across < last / Across ? Math.Min(last, at + Across) : at,
            Key.Left when upright => at % Across > 0 ? at - 1 : at,
            Key.Right when upright => at % Across < Across - 1 && at < last ? at + 1 : at,
            Key.Up => at % high == 0 ? null : at - 1,
            Key.Down => at % high < high - 1 && at < last ? at + 1 : at,
            Key.Left => Math.Max(at % high, at - high),
            _ => at + high <= last ? at + high : at,
        };
        if (to is { } next && next != at) Focus(next);
        return to is not null;
    }

    /// Back to the first tile.
    public void Rewind()
    {
        ScrollToHorizontalOffset(0);
        ScrollToVerticalOffset(0);
    }

    /// The homes share the row's width, all of them in sight; where that leaves them too narrow, they are wider and it turns.
    private void Fit()
    {
        var homes = tiles.FindAll(t => t.IsHome);
        if (upright)
        {
            line.ItemHeight = homes.Count == 0 ? DrawerTile.Row : DrawerTile.HomeRow;
            if (ActualWidth <= 0) return;
            double wide = Math.Floor((ActualWidth - line.Margin.Left - line.Margin.Right) / Across) - DrawerTile.Gap;
            foreach (var t in tiles) t.CardWidth = wide;
            foreach (var t in homes) t.CardHigh = DrawerTile.HomeUpright;
            return;
        }
        line.ItemHeight = homes.Count == 0 ? DrawerTile.Row : double.NaN;
        line.Height = homes.Count == 0 ? DrawerTile.Row * Rows : DrawerTile.HomeWhole;
        if (ActualWidth <= 0 || homes.Count == 0) return;
        double each = Math.Floor((ActualWidth - line.Margin.Left - line.Margin.Right) / homes.Count) - DrawerTile.Gap;
        foreach (var t in homes) t.CardWidth = each >= DrawerTile.HomeLeast ? each : DrawerTile.HomeTurned;
    }

    protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
    {
        base.OnPreviewMouseWheel(e);
        if (upright) return;
        ScrollToHorizontalOffset(HorizontalOffset - e.Delta);
        e.Handled = true; // the home above stays as it is
    }

    protected override void OnPreviewMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnPreviewMouseLeftButtonDown(e);
        (from, fromOffset, pressed, turning) = (e.GetPosition(this), HorizontalOffset, !upright, false);
    }

    /// Pressed and moved along the row first, the pointer turns it for as long as it stays in it: what is under it gets
    /// none of these moves. Above the row they are the tile's.
    protected override void OnPreviewMouseMove(MouseEventArgs e)
    {
        base.OnPreviewMouseMove(e);
        if (!pressed) return;
        if (e.LeftButton != MouseButtonState.Pressed)
        {
            pressed = turning = false;
            return;
        }
        var by = e.GetPosition(this) - from;
        if (!turning)
        {
            if (Math.Abs(by.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(by.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            if (ScrollableWidth <= 0 || Math.Abs(by.X) < Math.Abs(by.Y))
            {
                pressed = false;
                return;
            }
            turning = true;
            if (Mouse.Captured is null) CaptureMouse(); // pressed between two tiles
        }
        if (from.Y + by.Y < 0)
        {
            pressed = turning = false;
            return;
        }
        ScrollToHorizontalOffset(fromOffset - by.X);
        e.Handled = true;
    }

    /// Let go after a turn: no click on what is under the pointer.
    private void Release(object sender, MouseButtonEventArgs e)
    {
        bool turned = turning;
        pressed = turning = false;
        if (!turned) return;
        e.Handled = true;
        Mouse.Capture(null);
    }
}
