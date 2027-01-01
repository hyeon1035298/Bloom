using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The emoji view: groups of pictures (Section.Grid) under one another in the list's place, the groups' names side by side
/// over them. The arrow keys go both ways through every group; the chosen picture is the view's selected item, as a row
/// is elsewhere.
internal sealed partial class Launcher
{
    private readonly List<SymbolGrid> grids = new();
    private int gridAt, cellAt, cellColumn, cellColumns; // the chosen cell, the column ↑ ↓ keep to, and of how many it is one
    private readonly StackPanel gridTabs = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private Segmented? gridNames;
    private int groupsShown, markedGroup;

    /// A group's header with its room, what stays free under its pictures, and what a line brought into view keeps free
    /// at the view's edge.
    private static double GridHead => LauncherSpace.HeadAbove + LauncherSpace.HeadHeight + LauncherSpace.HeadBelow;
    private const double GridBelow = 3, GridEdge = 12;

    private ResultItem? SelectedCell => gridAt < grids.Count && cellAt < grids[gridAt].Items.Count ? grids[gridAt].Items[cellAt] : null;

    /// The window layout's picture of the screens (Launcher.Places.cs) and the events that move the view's choices.
    private void SetTopArea(Mode mode)
    {
        if (placeArea.Parent is null)
        {
            listArea.Children.Add(placeArea);
            scroll.ScrollChanged += (_, _) =>
            {
                if (grids.Count == 0) return;
                // The offset already names the destination. Keep the lines still on their way out of the view.
                double shift = ScrollGlide.Shift(scroll);
                SeeGrids(scroll.VerticalOffset - Math.Max(0, shift), scroll.ViewportHeight + Math.Abs(shift), shift < 0);
            };
            bar.SizeChanged += (_, e) =>
            {
                if (e.WidthChanged) FitChoices();
            };
        }
        TakeNames();
        SetPlaces(mode == Mode.Layout);
    }

    /// A group's pictures, wired to select and run as a row is.
    private SymbolGrid AddGrid(Section s)
    {
        var (pictures, beside) = (LauncherSpace.WideListShare, LauncherSpace.SidePreviewShare);
        double whole = (body.ActualWidth > 0 ? body.ActualWidth : Width) - contentCard.Edges.Left - contentCard.Edges.Right;
        double width = whole * pictures / (pictures + beside);
        var g = new SymbolGrid(s.Items, width - 2 * LauncherSpace.RowEdge) { Margin = new Thickness(LauncherSpace.RowEdge, 0, LauncherSpace.RowEdge, GridBelow) };
        int at = grids.Count;
        g.Clicked = i =>
        {
            SelectCell(at, i, false);
            RunSelected(null);
        };
        g.RightClicked = i =>
        {
            SelectCell(at, i, false);
            OpenActions();
        };
        grids.Add(g);
        return g;
    }

    /// The grids just built: their names over them, the first screen of pictures, and the kept item chosen (true) or the
    /// first one.
    private bool OpenGrids(List<Section> shown, string? keepId)
    {
        var groups = shown.Where(s => s.Grid).ToList();
        if (groups.Count > 1)
        {
            groupNames = groups.ConvertAll(s => s.Tab ?? s.Title ?? "");
            gridNames = new Segmented(groupNames.Select((name, i) => (TabKey(i), name)), TabKey(0), form: SegmentedForm.Bar)
            {
                ToolTip = Tr("Ctrl+Tab으로 전환", "Ctrl+Tab to switch"),
            };
            gridNames.Picked += key => GoToGrid(int.Parse(key, System.Globalization.CultureInfo.InvariantCulture));
            gridTabs.Children.Add(gridNames);
            if (gridTabs.Parent is not null) FitGridTabs();
        }
        // not laid out yet: the whole body's height, which the list's is never more than
        SeeGrids(keepId is null ? 0 : scroll.VerticalOffset, body.ActualHeight > 0 ? body.ActualHeight : Height);
        // the same picture can stand in two groups: the place it was chosen in comes before the first it is found in
        (int grid, int cell) kept = keepId is null ? (-1, -1) : SelectedCell?.Id == keepId ? (gridAt, cellAt)
            : grids.Select((g, i) => (i, g.Items.FindIndex(x => x.Id == keepId))).FirstOrDefault(x => x.Item2 >= 0, (-1, -1));
        SelectCell(Math.Max(0, kept.grid), Math.Max(0, kept.cell), false);
        return kept.cell >= 0;
    }

    private List<string> groupNames = new(); // the groups of the grids shown

    /// As in Files, the groups beyond the search line are behind the last button. Leave room for its widest
    /// name so that scrolling through the pictures never moves the tabs.
    private void FitGridTabs()
    {
        if (gridNames is null) return;
        var more = OtherKinds(groupNames.MaxBy(name => TextWidth.Of(name, 13, Theme.Regular)), PickGrid);
        more.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        groupsShown = gridNames.FitBar(LineRoom() - KindsBoxLeast, more.DesiredSize.Width);
        ShowGridChoice();
    }

    private void ShowGridChoice()
    {
        gridNames!.Set(markedGroup < groupsShown ? TabKey(markedGroup) : "");
        if (gridTabs.Children.Count > 1) gridTabs.Children.RemoveAt(1);
        if (groupsShown < groupNames.Count)
        {
            string? label = markedGroup < groupsShown ? null : groupNames[markedGroup];
            var more = OtherKinds(label, PickGrid);
            if (groupsShown == 0 && !KindsFit(more)) more = OtherKinds(null, PickGrid);
            gridTabs.Children.Add(more);
        }
    }

    private void PickGrid(FrameworkElement near) => Choose(Tr("이모지와 기호", "Emoji and symbols"),
        groupNames.Select((name, i) => new ActionItem { Title = name, On = i == markedGroup, StayOpen = true, Run = () => GoToGrid(i) }).ToList(),
        near, select: markedGroup);

    private void TakeNames()
    {
        gridTabs.Children.Clear();
        gridNames = null;
        groupNames.Clear();
        markedGroup = 0;
    }

    /// The search line's room for the words typed and a view's choices after them: what its lead, the view's chip and the
    /// buttons at its end leave.
    private double LineRoom()
    {
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        double room = bar.ActualWidth > 0 ? bar.ActualWidth : Width / Theme.Scale - bar.Margin.Left - bar.Margin.Right;
        cornerPiece.InvalidateMeasure(); // a button in it that came or went told only the row they stand in
        foreach (var part in new FrameworkElement[] { lead, chip, cornerPiece })
        {
            part.Measure(free);
            room -= part.DesiredSize.Width;
        }
        return room;
    }

    /// The choices at the search line's end fitted to it again: it is wider or narrower, or a button beside them came or went.
    private void FitChoices()
    {
        if (Mode == Mode.Files) FitFileTabs();
        else if (Mode == Mode.Emoji) FitGridTabs();
    }

    private static string TabKey(int grid) => grid.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// Where each group's pictures start in the list, worked out from their counts: the groups are all the list holds, and
    /// the places are needed before it is laid out.
    private List<double> GridTops()
    {
        double y = list.Margin.Top;
        var tops = new List<double>(grids.Count);
        foreach (var g in grids)
        {
            tops.Add(y += GridHead);
            y += SymbolGridWalk.Lines(g.Items.Count, g.Columns) * SymbolGrid.LineHeight + GridBelow;
        }
        return tops;
    }

    /// The grids told which of their lines are in view, `top` down the list on a view `height` high.
    private void SeeGrids(double top, double height, bool up = false)
    {
        var tops = GridTops();
        for (int i = 0; i < grids.Count; i++) grids[i].See(top - tops[i], top + height - tops[i], up);
        MarkTab();
    }

    /// The name lit is the chosen picture's group, or with that out of view the group at the top of it.
    private void MarkTab()
    {
        if (gridNames is null || gridAt >= grids.Count) return;
        var tops = GridTops();
        double top = scroll.VerticalOffset, line = LineTop(tops[gridAt], cellAt);
        bool seen = line + SymbolGrid.LineHeight > top && line < top + scroll.ViewportHeight;
        int at = seen ? gridAt : Math.Max(0, tops.FindLastIndex(t => t - GridHead <= top + 1));
        if (at == markedGroup) return;
        markedGroup = at;
        ShowGridChoice();
    }

    private double LineTop(double gridTop, int cell) => gridTop + cell / grids[0].Columns * SymbolGrid.LineHeight;

    private void SelectCell(int grid, int cell, bool bring = true, bool keepColumn = false)
    {
        if (grids.Count == 0) return;
        if (gridAt < grids.Count) grids[gridAt].Choose(-1);
        (gridAt, cellAt) = (grid, cell);
        if (!keepColumn) TakeColumn();
        grids[grid].Choose(cell);
        if (bring) BringCell();
        MarkTab();
        ShowPreview(SelectedCell);
        UpdateChrome();
    }

    private void TakeColumn() => (cellColumn, cellColumns) = (cellAt % grids[gridAt].Columns, grids[gridAt].Columns);

    /// The chosen picture's line scrolled into sight, a group's first with its header.
    private void BringCell()
    {
        ScrollGlide.End(scroll);
        double top = LineTop(GridTops()[gridAt], cellAt), end = top + SymbolGrid.LineHeight;
        if (cellAt < grids[gridAt].Columns) top -= GridHead;
        if (top - GridEdge < scroll.VerticalOffset) scroll.ScrollToVerticalOffset(top - GridEdge);
        else if (end + GridEdge > scroll.VerticalOffset + scroll.ViewportHeight) scroll.ScrollToVerticalOffset(end + GridEdge - scroll.ViewportHeight);
    }

    /// A group by its name over the list: its header at the top of the view, its first picture chosen.
    private void GoToGrid(int grid)
    {
        if (grid >= grids.Count) return;
        ScrollGlide.End(scroll);
        scroll.ScrollToVerticalOffset(GridTops()[grid] - GridHead - list.Margin.Top);
        SelectCell(grid, 0, false);
    }

    /// Ctrl+Tab: the next group, or the one before.
    private void StepGrid(int d) => GoToGrid((gridAt + d + grids.Count) % Math.Max(1, grids.Count));

    /// The arrow keys and Page Up, Page Down in the grids. ← → stay the search line's while its caret is in the words.
    private bool GridKey(Key key)
    {
        if (grids.Count == 0) return false;
        if (key is Key.Left or Key.Right && (box.SelectionLength > 0 || box.CaretIndex < box.Text.Length)) return false;
        int page = Math.Max(2, (int)(scroll.ViewportHeight / SymbolGrid.LineHeight) - 1);
        var (dx, dy) = key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), Key.PageUp => (0, -page), Key.PageDown => (0, page), _ => (0, 0) };
        if (dx == 0 && dy == 0) return false;
        if (cellColumns != grids[0].Columns) TakeColumn(); // the launcher was made wider or narrower since
        var (grid, cell) = SymbolGridWalk.Step(grids.ConvertAll(g => g.Items.Count), grids[0].Columns, gridAt, cellAt, cellColumn, dx, dy);
        SelectCell(grid, cell, keepColumn: dy != 0);
        return true;
    }

    /// The digits of the first nine pictures, over the groups in their order (Alt held).
    private void ShowGridNumbers(bool on)
    {
        int given = 0;
        foreach (var g in grids)
        {
            int count = on ? Math.Min(NumberedRows - given, g.Items.Count) : 0;
            g.ShowNumbers(given + 1, count);
            given += count;
        }
    }

    /// Alt+digit: the picture `n` places from the first, chosen and run.
    private void RunNumberedCell(int n)
    {
        for (int grid = 0; grid < grids.Count; n -= grids[grid].Items.Count, grid++)
        {
            if (n >= grids[grid].Items.Count) continue;
            SelectCell(grid, n, false);
            RunSelected(null);
            return;
        }
    }

    /// QA: a key as the grids take it.
    public bool GridKeyForQa(Key key) => GridKey(key) || PlaceKey(key);
}
