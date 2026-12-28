using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The layer over the home draws an outline and the tools of the chosen block. It
/// measures nothing of the home and moves none of it: after each layout what lies on it is put where the blocks have come
/// to stand. The mouse is the layer's wherever a block is, but for the few things that work while the home is edited
/// (EditThrough).
internal sealed partial class Launcher
{
    /// The outline of a block, inside the edge of its plate.
    private const double OutlineInside = -3;

    /// … and from the end of its box where another block shares the plate there: with its ring clear of the line between them.
    private const double OutlineFromLine = 0;

    /// The outline of one part of the blocks drawn as one: past what the part shows, at its sides and over and under it.
    private const double PartBeside = 8, PartEnds = 6;

    /// What is to be seen over and under a block scrolled into sight, where the view has the room.
    private const double BringEnds = 30;

    private HomeEditLayer? editLayer;
    private bool editWatched; // the layer follows each layout
    private bool marksOld; // what lies on it is of an earlier drawing of the home, or of another choice

    /// What lies over one block. `Box`: its box in the columns. `Head`: its title line, null where it has none. `Shares`:
    /// whether it lies on the plate of the block above it; null: there is none it could share (HomeColumns.Shares).
    private sealed record BlockMark(EditedBlock Block, FrameworkElement Box, Grid? Head, bool? Shares, HomeLayerNames? Names);

    private readonly List<BlockMark> marks = [];
    private readonly List<(FrameworkElement What, Func<Rect> Where)> laidOver = []; // everything on it, and where that goes now (Rect.Empty: nowhere)
    private readonly List<UIElement> headEnds = []; // what of the title lines the chosen one's tools stand in the place of: their ends, and a title too where a line is full
    private HeadChoice? chosenPeriod; // the chosen token block's period, which can be picked while it is to be seen

    /// The home was drawn or its choice changed: the layer comes, follows, or goes with the end of 홈 편집.
    private void FollowHome()
    {
        ShowPanel();
        if (!EditsHome)
        {
            if (!editWatched) return;
            editWatched = false;
            LayoutUpdated -= OnEditLayout;
            DropEditLayer();
            return;
        }
        marksOld = true;
        if (editWatched) return;
        editWatched = true;
        LayoutUpdated += OnEditLayout;
    }

    /// Told of every layout there is, those of Bloom's other windows while the launcher is hidden too.
    private void OnEditLayout(object? sender, EventArgs e)
    {
        if (IsVisible) PlaceEdit();
    }

    /// Everything on the layer where it belongs in the layout as it is now, made first where it is not there yet.
    private void PlaceEdit()
    {
        if (!EditsHome || hold is { Lifted: true } || !MakeEditLayer()) return;
        if (marksOld || marks.Find(m => m.Block == ChosenBlock) is { } mark && mark.Shares != SharesAbove(mark.Box))
        {
            marksOld = false;
            ClearMarks();
        }
        if (tried is null) // a finished home shown in the place of the user's has nothing to edit
            foreach (var block in editedBlocks)
                if (!marks.Exists(m => m.Block == block) && BoxOf(block) is { } box) Mark(block, box);
        if (panel is null) CrossCommands();
        editLayer!.Follow();
        foreach (var (what, where) in laidOver) StandAt(what, where());
        PlaceOutline();
    }

    private static void StandAt(FrameworkElement what, Rect at)
    {
        what.Visibility = at.IsEmpty ? Visibility.Hidden : Visibility.Visible;
        if (at.IsEmpty) return;
        Canvas.SetLeft(what, Math.Round(at.X));
        Canvas.SetTop(what, Math.Round(at.Y));
        if (at.Width > 0) what.Width = at.Width;
        if (at.Height > 0) what.Height = at.Height;
    }

    /// The layer over the blocks as they stand now. False before their first layout.
    private bool MakeEditLayer()
    {
        if (editLayer is not null) return true;
        if (AdornerLayer.GetAdornerLayer(list) is not { } room) return false;
        editLayer = new HomeEditLayer(list, scroll) { Through = EditThrough, Pointer = EditPointer };
        editLayer.MouseLeftButtonDown += (_, e) => PressHome(e);
        editLayer.MouseRightButtonUp += (_, e) =>
        {
            if (Busy || MarkAt(e.GetPosition(editLayer)) is not { } m) return;
            e.Handled = true;
            ChooseBlock(m.Block.Key);
            ShowBlockMenu(m.Block.Key, keyed: false);
        };
        WireHold(editLayer);
        editLayer.Outline.Dragged += StretchBy;
        editLayer.Outline.Done += StretchDone;
        editLayer.Outline.Reset += () => { if (ChosenBlock is { } block) ResetSize(block.Keys); };
        room.Add(editLayer);
        return true;
    }

    private void DropEditLayer()
    {
        ClearMarks();
        if (editLayer is null) return;
        if (VisualTreeHelper.GetParent(editLayer) is AdornerLayer room) room.Remove(editLayer);
        editLayer = null;
    }

    private void ClearMarks()
    {
        foreach (var end in headEnds) end.Visibility = Visibility.Visible;
        headEnds.Clear();
        LeaveEnds(false);
        crossed.Clear();
        marks.Clear();
        chosenPeriod = null;
        foreach (var (what, _) in laidOver) ((Panel)what.Parent).Children.Remove(what);
        laidOver.Clear();
    }

    /// The tools out of sight while a block is lifted, and back; the ends of the title lines and of the commands the other
    /// way round.
    private void ShowTools(bool on)
    {
        if (editLayer is null) return;
        var shown = on ? Visibility.Visible : Visibility.Hidden;
        editLayer.Tools.Visibility = editLayer.Outline.Visibility = shown;
        foreach (var end in headEnds) end.Visibility = on ? Visibility.Hidden : Visibility.Visible;
        LeaveEnds(on);
    }

    // ── the blocks' marks ───────────────────────────────────────────────────────────────────────

    private void Mark(EditedBlock block, FrameworkElement box)
    {
        var m = new BlockMark(block, box, HeadIn(box), SharesAbove(box), box is Grid { Children: [HomeBlockView view] } ? view.Names : null);
        marks.Add(m);
        var on = editLayer!.Tools;
        // without a title the block's own − is on the corner that the one of a chosen part takes
        if (ChosenBlock == block) MarkChosen(m, on);
    }

    /// `what` put on `on`, where `where` says after each layout.
    private void Over(Panel on, FrameworkElement what, Func<Rect> where)
    {
        on.Children.Add(what);
        laidOver.Add((what, where));
    }

    /// The − that takes the blocks `keys` off the home.
    private FrameworkElement? BoxOf(EditedBlock b) => homeGrid.Children.OfType<FrameworkElement>().FirstOrDefault(c => c.Tag is string key && key == b.Key);

    /// The first of the things of type `T` under `root`, itself one of them, but for what is put away.
    private static T? In<T>(DependencyObject root, Predicate<T>? like = null) where T : class
    {
        if (root is UIElement { Visibility: Visibility.Collapsed }) return null;
        if (root is T it && like?.Invoke(it) != false) return it;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (In(VisualTreeHelper.GetChild(root, i), like) is { } found) return found;
        return null;
    }

    private static Grid? HeadIn(FrameworkElement box) => In<Grid>(box, g => g.Tag == Section2.HeadTag);

    /// What is drawn for `key` alone in a block drawn for several.
    private FrameworkElement? PartOf(EditedBlock block, string key)
    {
        if (block.Keys.Count < 2 || BoxOf(block) is not { } box) return null;
        if (key == TokenViews.Chart) return In<TokenDays>(box, _ => true);
        return In<HomeCardBox>(box, b => b.Tag is string part && part == key);
    }

    /// Where `el` is on the layer it is under; Rect.Empty where it is not to be seen.
    private Rect BoxIn(FrameworkElement el) =>
        editLayer is { AdornedElement: var under } && el.IsVisible && el.IsDescendantOf(under) ? el.TransformToAncestor(under).TransformBounds(new Rect(el.RenderSize)) : Rect.Empty;

    private bool? SharesAbove(FrameworkElement box) => homeGrid.Shares(box);

    /// Whether the block in `box` shares its plate with the one above it, and with the one under it.
    private (bool Above, bool Below) SharesOf(FrameworkElement box)
    {
        var over = homeGrid.PlaceOf(box);
        return (SharesAbove(box) == true, homeGrid.Children.OfType<FrameworkElement>().Any(c => SharesAbove(c) == true && Math.Abs(homeGrid.PlaceOf(c).Left - over.Left) < 1 && Math.Abs(homeGrid.PlaceOf(c).Top - over.Bottom - HomeGrid.Gap) < 1));
    }

    /// The outline of a block's box `box`, and how round its corners are.
    private (Rect At, CornerRadius Corners) OutlineOf(FrameworkElement box)
    {
        var at = BoxIn(box);
        if (at.IsEmpty) return (at, default);
        at.Height = homeGrid.SeenHeight(box);
        if (stretch is not null && box.Tag is string key && homeGrid.PreviewBox(key) is { IsEmpty: false } preview)
            at = new Rect(homeGrid.TranslatePoint(preview.Location, list), preview.Size);
        var plate = at;
        var (above, below) = SharesOf(box);
        double top = above ? at.Y + OutlineFromLine : plate.Y + OutlineInside, end = below ? at.Bottom - OutlineFromLine : plate.Bottom - OutlineInside;
        return (new Rect(plate.X + OutlineInside, top, Math.Max(0, plate.Width - 2 * OutlineInside), Math.Max(0, end - top)), Radii.Grown(homeGrid.CornersOf(box), -OutlineInside));
    }

    /// The same of one part of the blocks drawn as one: round what it shows, without the room that parts it from the next,
    /// and inside the outline of them all.
    private (Rect At, CornerRadius Corners) PartOutline(FrameworkElement part)
    {
        var at = BoxIn(part);
        if (at.IsEmpty) return (at, default);
        var pad = part is HomeCardBox { Child: SmoothBorder strip } ? strip.Padding : default;
        var shows = Rect.Inflate(new Rect(at.X + pad.Left, at.Y + pad.Top, Math.Max(0, at.Width - pad.Left - pad.Right), Math.Max(0, at.Height - pad.Top - pad.Bottom)), PartBeside, PartEnds);
        if (ChosenBlock is { } block && BoxOf(block) is { } all) shows.Intersect(OutlineOf(all).At);
        return (shows, Radii.Card);
    }

    /// A − with its middle at `middle`.
    private Rect TitleOf(BlockMark m)
    {
        if (m.Head is not { Children: [FrameworkElement words, ..] } head || BoxIn(head) is not { IsEmpty: false } line || BoxIn(words) is not { IsEmpty: false } at) return Rect.Empty;
        double wide = words.HorizontalAlignment == HorizontalAlignment.Left ? at.Width : Math.Min(words.DesiredSize.Width, at.Width);
        return new Rect(at.X, line.Y, wide, line.Height);
    }

    // ── the mouse ───────────────────────────────────────────────────────────────────────────────

    /// The block at `p`, by its outline first: two columns' boxes lie a little over each other.
    private BlockMark? MarkAt(Point p) =>
        marks.Find(m => OutlineOf(m.Box).At.Contains(p)) ?? marks.Find(m => BoxIn(m.Box).Contains(p));

    private string? PartAt(BlockMark m, Point p) => m.Block.Keys.Count < 2 ? null : m.Block.Keys.FirstOrDefault(key => PartOf(m.Block, key) is { } part && BoxIn(part).Contains(p));

    /// What works on the home while it is edited, and has the mouse for itself: the handles between two columns, the
    /// favorites' icons, which are ordered by a drag, and the chosen token block's periods.
    private bool EditThrough(Point p)
    {
        if (Busy || tried is not null) return false;
        if (chosenPeriod is { IsVisible: true } period && BoxIn(period).Contains(p)) return true;
        foreach (var mark in marks)
            if (mark.Names is { } names && BoxIn(names).Contains(p)) return true;
        return strips.Exists(s => !BoxIn(s.Icons).IsEmpty && s.Icons.OnFavorite(list.TranslatePoint(p, s.Icons)));
    }

    private Cursor EditPointer(Point p) => hold is { Lifted: true } || MarkAt(p) is not null ? Cursors.SizeAll : Cursors.Arrow;

    /// The home pressed: the block there is held, and chosen where it is let go without a drag (its title: folded, or
    /// opened, unless the panel is out, which has that); of blocks drawn as one, the part pressed, or by the title line all
    /// of them. Those without a title are held and chosen together until one of them is chosen (ChooseIcons). Beside the
    /// blocks nothing is chosen any more.
    private void PressHome(MouseButtonEventArgs e)
    {
        e.Handled = true; // the search line keeps the focus
        if (tried is not null)
        {
            box.Focus(); // the tile that shows it had the keyboard: the user's home comes back
            return;
        }
        var p = e.GetPosition(editLayer);
        if (homeGrid.PreviewBox(HomeSizing.Free).Contains(list.TranslatePoint(p, homeGrid)))
        {
            PressFold(false);
            PickDrawerTab(AllTab);
            drawer?.ShowTab(AllTab);
            if (panel is null) drawer?.TakeFocus();
            return;
        }
        if (MarkAt(p) is not { } m)
        {
            ChooseBlock(null);
            return;
        }
        var block = m.Block;
        string? part = PartAt(m, p);
        bool folds = panel is null && block.Keys.Count == 1 && TitleOf(m).Contains(p);
        Press(editLayer!, block.Key, m.Box, e, folds ? () => FoldBlock(block.Key, !block.Folded) : m.Head is null ? () => ChooseIcons(part ?? block.Key) : () => ChooseBlock(part ?? block.Key, part is not null));
        if (hold is not { } h) return;
        h.Keys = block.Keys;
        if (ChosenPlate is { } group && group.Contains(block.Key)) h.Group = group;
        if (part is null || m.Head is null && chosen != (part, true)) return;
        var alone = PartOf(block, part)!;
        hold = new Hold { Source = h.Source, Key = part, Part = alone, From = h.From, At = h.At, Grab = e.GetPosition(alone), Click = h.Click };
    }

    // ── the chosen one ──────────────────────────────────────────────────────────────────────────

    /// The outline round the chosen block, or the one part of it, with its handles; none: gone.
    private void PlaceOutline()
    {
        var mark = ChosenBlock is { } block ? marks.Find(m => m.Block == block) : null;
        var (at, corners) = mark is null ? (Rect.Empty, default) : ChosenOutline(mark);
        var outline = editLayer!.Outline;
        outline.Show(at, corners, !at.IsEmpty && CanLower(mark!), !at.IsEmpty && CanWiden(mark!), !at.IsEmpty && CanLower(mark!) && homeGrid.PlaceOf(mark!.Box).Top > HomeGrid.Module);
        AutomationProperties.SetName(outline, mark is null ? "" : NameOf(ChosenKeys));
    }

    /// Round what is chosen of the block `mark` is on: all of its plate, one part of it, or itself.
    private (Rect At, CornerRadius Corners) ChosenOutline(BlockMark mark) =>
        ChosenPlate is { } group ? (BoundsOf(group), Radii.Card)
        : chosen is { Part: true } c && PartOf(mark.Block, c.Key) is { } part ? PartOutline(part)
        : OutlineOf(mark.Box);

    /// The chosen one scrolled into sight with a little of what is above and below it; its upper end, where its tools are,
    /// if it is higher than the view.
    private void BringChosen() => ScrollFor(BringWhole);

    /// It is asked for in what the view scrolls: a strip of icons scrolls by itself, and would cut off what is beside it.
    private void BringWhole(FrameworkElement at)
    {
        if (scroll.Content is not FrameworkElement all || !at.IsDescendantOf(all)) return;
        double high = scroll.ViewportHeight, ends = Math.Clamp((high - at.ActualHeight) / 2, 0, BringEnds);
        var place = Rect.Offset(at.TransformToAncestor(all).TransformBounds(new Rect(at.RenderSize)), Ahead(at));
        all.BringIntoView(new Rect(place.X, place.Y - ends, place.Width, Math.Min(place.Height + 2 * ends, high)));
    }

    /// The chosen one again in sight where the drawer, open again after a drag or a new size, covers its lower end: all of
    /// it, or (`low`) that end, which the mouse has just let go of.
    private void BringFromUnder(bool low = false) => ScrollFor(at =>
    {
        double under = at.TranslatePoint(new Point(0, at.ActualHeight), scroll).Y + Ahead(at).Y - scroll.ViewportHeight;
        if (under <= 0) return;
        if (low) scroll.ScrollToVerticalOffset(scroll.VerticalOffset + under + BringEnds);
        else BringWhole(at);
    });

    /// `bring` for the chosen one as laid out after the change before this, and once more where rows of the home are still
    /// to come, which bring the view back to where it was. It goes by where the blocks belong, on their way there or not.
    private void ScrollFor(Action<FrameworkElement> bring)
    {
        void Now()
        {
            UpdateLayout();
            if (ChosenBlock is not { } block) return;
            FrameworkElement? at = chosen is { Part: true } c ? PartOf(block, c.Key) : null;
            at ??= BoxOf(block);
            if (at is null) return;
            double was = scroll.VerticalOffset;
            bring(at);
            UpdateLayout();
            ComeAfter(scroll.VerticalOffset - was);
        }
        Now();
        if (drawTo is not null) Dispatcher.BeginInvoke(Now, DispatcherPriority.ContextIdle);
    }
}
