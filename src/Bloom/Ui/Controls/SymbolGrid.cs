using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// Emoji and symbols in lines of equal cells. Only the lines in view have cells (See, told by the list that scrolls it),
/// so a group of hundreds opens as fast as one of a dozen; the lines out of view keep their room.
internal sealed class SymbolGrid : Panel
{
    /// The least a cell is wide (twelve across the launcher's own width) and a line's height.
    private const double LeastWidth = 66;
    public const double LineHeight = 57;

    /// One extra line of controls on either side; a further band of pictures in the direction of travel.
    private const int Spare = 1;
    private const int Ahead = 8;

    public readonly List<ResultItem> Items;
    private readonly Dictionary<int, SymbolCell> cells = new();
    private int from, to; // the lines in view, `to` past the last
    private int chosen = -1, firstNumber, numbered;

    /// A cell was clicked, by its place in Items.
    public Action<int>? Clicked, RightClicked;

    /// `width`: what it will be laid out in, as far as is known, for its columns until then.
    public SymbolGrid(List<ResultItem> items, double width)
    {
        Items = items;
        Columns = ColumnsIn(width);
        // laid out to the same dips at another scale, the cells are not drawn again by themselves
        Loaded += (_, _) =>
        {
            Theme.ScaleChanged -= Rescaled;
            Theme.ScaleChanged += Rescaled;
        };
        Unloaded += (_, _) => Theme.ScaleChanged -= Rescaled;
    }

    private void Rescaled(double from, double to) => Redraw();

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        Redraw();
    }

    /// The pictures at the pixels they take now (SymbolCell.Load).
    private void Redraw()
    {
        foreach (UIElement cell in Children) cell.InvalidateVisual();
    }

    public int Columns { get; private set; }

    /// The columns a grid as wide as `width` has.
    private static int ColumnsIn(double width) => Math.Max(1, (int)(width / LeastWidth));

    /// The part of it in view, from `top` to `bottom` in its own coordinates.
    public void See(double top, double bottom, bool up = false)
    {
        // A fast wheel can cross a line before the worker finishes the preceding one. Warm only
        // the approaching pictures, not the controls, and keep all actual cells ahead of them.
        if (IsVisible && !ColorEmoji.Broken && Motion.Moves) Warm(top, bottom, up);
        int first = Math.Max(0, (int)Math.Floor(top / LineHeight) - Spare), last = Math.Max(first, (int)Math.Ceiling(bottom / LineHeight) + Spare);
        if (first == from && last == to) return;
        (from, to) = (first, last);
        InvalidateMeasure();
    }

    private void Warm(double top, double bottom, bool up)
    {
        int line = up ? (int)Math.Floor(top / LineHeight) - Spare : (int)Math.Ceiling(bottom / LineHeight) + Spare;
        int start = Math.Max(0, up ? line - Ahead : line) * Columns;
        int end = Math.Min(Items.Count, (up ? line : line + Ahead) * Columns);
        if (start >= end) return;
        int pixels = SymbolCell.PicturePixels(this);
        bool dark = Theme.P.Dark;
        for (int i = start; i < end; i++)
        {
            int at = up ? end - 1 - (i - start) : i;
            if (Items[at].Icon is { Text: { } text, Emoji: true } && !ColorEmoji.TryCached(text, pixels, dark, out _))
                Icons.RequestEmoji(text, pixels, dark, null);
        }
    }

    /// Lights cell `i` (-1: none).
    public void Choose(int i)
    {
        if (cells.TryGetValue(chosen, out var was)) was.Chosen = false;
        chosen = i;
        if (cells.TryGetValue(i, out var now)) now.Chosen = true;
    }

    /// The first `count` cells show the digits that run them, from `first` on.
    public void ShowNumbers(int first, int count)
    {
        (firstNumber, numbered) = (first, count);
        foreach (var (i, cell) in cells) cell.Number = NumberOf(i);
    }

    private int? NumberOf(int i) => i < numbered ? firstNumber + i : null;

    /// The cell in view at `i`; null when its line is not.
    public SymbolCell? CellAt(int i) => cells.GetValueOrDefault(i);

    /// Verify the actual children, not the range requested by See: measure and picture loading
    /// can both lag that request. Include partial rows at both ends of the travelling strip.
    internal bool ReadyForPicture(double top, double bottom)
    {
        if (!IsArrangeValid || ActualHeight <= 0 && Items.Count != 0) return false;
        if (bottom <= 0 || top >= ActualHeight) return true;
        int start = Math.Max(0, (int)Math.Floor(top / LineHeight)) * Columns;
        int end = Math.Min(Items.Count, (int)Math.Ceiling(bottom / LineHeight) * Columns);
        for (int i = start; i < end; i++)
            if (!cells.TryGetValue(i, out var cell) || !cell.ReadyForPicture) return false;
        return true;
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        Columns = ColumnsIn(availableSize.Width);
        int start = Math.Min(Items.Count, from * Columns), end = Math.Min(Items.Count, to * Columns);
        List<int>? gone = null;
        foreach (int i in cells.Keys)
            if (i < start || i >= end) (gone ??= new()).Add(i);
        if (gone is not null)
            foreach (int i in gone)
            {
                Children.Remove(cells[i]);
                cells.Remove(i);
            }
        List<SymbolCell>? fresh = null;
        for (int i = start; i < end; i++)
        {
            if (cells.ContainsKey(i)) continue;
            int at = i;
            var cell = new SymbolCell(Items[i], _ => Clicked?.Invoke(at), _ => RightClicked?.Invoke(at)) { Chosen = i == chosen, Number = NumberOf(i) };
            cells[i] = cell;
            Children.Add(cell);
            (fresh ??= new()).Add(cell);
        }
        // the last asked for is drawn first (Icons): asked from the end, the pictures come in from the top
        if (fresh is not null)
            for (int i = fresh.Count - 1; i >= 0; i--) fresh[i].Load();
        var room = new Size(availableSize.Width / Columns, LineHeight);
        foreach (UIElement cell in Children) cell.Measure(room);
        return new Size(availableSize.Width, SymbolGridWalk.Lines(Items.Count, Columns) * LineHeight);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double width = finalSize.Width / Columns;
        foreach (var (i, cell) in cells) cell.Arrange(new Rect(i % Columns * width, i / Columns * LineHeight, width, LineHeight));
        return finalSize;
    }
}
