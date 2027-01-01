using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The navigation lives outside the launcher's own layout. Its handles, input, tool panes,
/// editing overlays and drop targets consequently stay in the same coordinate system.
internal sealed partial class Launcher
{
    private const double WideThreshold = 898;
    private const int RailWide = 272, RailNarrow = 212;

    /// The least width of a launcher with the sidebar open (dip at 100 %): the page beside it is as wide as the least launcher's.
    internal const int SidebarFrom = LauncherSize.MinWidth + RailNarrow;

    /// What the window's frame and the rounding to whole pixels take of that.
    private const double FrameRoom = 4;

    /// Three 260-DIP blocks plus gaps, frame, scroll edge and a rounding allowance. The rail gives way for them as far as it can.
    private const double PageForThree = 864;

    /// How wide the sidebar is in a launcher of `width` inside its frame; 0: there is no room for the least page beside it.
    internal static double SidebarWidth(double width) => width < SidebarFrom - FrameRoom ? 0
        : Math.Clamp(Math.Min(width - PageForThree, Math.Round(width * .23)), RailNarrow, RailWide);

    /// How wide the work area is that the launcher was last put on (dip at 100 %).
    private double across = double.PositiveInfinity;
    private static double PageInset => UiStyle.Liquid ? 8 : 0;
    private readonly Grid workspace = new();
    private readonly SmoothBorder workspaceBack = new() { IsHitTestVisible = false };
    private readonly SmoothBorder workspacePage = new();
    private readonly Border railDivider = new() { BorderThickness = new Thickness(RailLine, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };

    /// The line between the open rail and the page.
    private const double RailLine = 1;

    private bool workspaceGlass;
    private readonly ColumnDefinition railColumn = new() { Width = new GridLength(0) };
    private readonly Grid railHost = new() { Visibility = Visibility.Collapsed, HorizontalAlignment = HorizontalAlignment.Left, ClipToBounds = true };
    private readonly Grid shelfHost = new() { Visibility = Visibility.Collapsed, Margin = new Thickness(12, 0, 4, 0) };
    private InvokeBorder? railToggle;
    private (double Rail, bool Can, bool Shelf, bool Sheet, bool Pages, bool Pinned, bool Chat, bool Edit, Mode? Tool, bool Back, bool Board, int Theme, string Lang)? workspaceKey;

    private void WireWorkspace()
    {
        workspace.ColumnDefinitions.Add(railColumn);
        workspace.ColumnDefinitions.Add(new ColumnDefinition());
        Grid.SetColumnSpan(workspaceBack, 2);
        workspace.Children.Add(workspaceBack);
        Grid.SetColumn(workspacePage, 1);
        workspace.Children.Add(workspacePage);
        // The paper moves independently of the live controls; only it changes scale.
        Grid.SetColumn(layout, 1);
        workspace.Children.Add(layout);
        // Keep the navigation at its natural width while the column gives the room back to the page.
        Grid.SetColumnSpan(railHost, 2);
        workspace.Children.Add(railHost);
        workspacePage.RenderTransform = pageFit;

        // The same text box, drag handle and IME stay put when the first letter is typed.
        homeShortcuts = BarButton(G.Add, Tr("더보기", "More"), OpenHomeShortcuts);
        homeShortcuts.Visibility = Visibility.Collapsed;
        corner.Children.Insert(0, homeShortcuts);
        layout.Children.Insert(layout.Children.IndexOf(bar), toolHeading);
        MakeHandle(toolHead);
        // The same element owns focus and automation on both sides of the moving page edge.
        railToggle = new InvokeBorder(ToggleRail)
        {
            Width = BarButtonSize,
            Height = BarButtonSize,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Role = () => Radii.Control(BarButtonSize),
            Child = new System.Windows.Shapes.Path
            {
                Data = RailGlyph,
                Width = BarGlyph,
                Height = BarGlyph,
                Stroke = Theme.P.TextDim,
                StrokeThickness = 1,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
            IsOn = () => railColumn.Width.Value > 0,
        };
        railToggle.TakePointer(plane: true);
        railToggle.TakeKeyboard();
        Grid.SetColumnSpan(railToggle, 2);
        workspace.Children.Add(railToggle);
        actions.IsVisibleChanged += (_, e) =>
        {
            if (e.NewValue is true && revealRail.Running) FinishRail();
        };
        workspace.SizeChanged += (_, _) =>
        {
            if (makingRoom) return;
            if (revealRail.Running) FinishRail();
            bool editing = EditShelf;
            SyncWorkspace();
            if (editing != EditShelf && EditsHome) UpdateChrome();
        };
    }

    private void ToggleRail()
    {
        var s = Settings.Current;
        s.HomeSidebarHidden = !s.HomeSidebarHidden;
        Settings.Save();
        // The button survives the slide. A keyboard press stays on it, a click leaves the editor alone.
        if (s.HomeSidebarHidden && railHost.IsKeyboardFocusWithin) FocusBox();
        RefreshHomeSidebar();
    }

    private void SyncWorkspace()
    {
        if (railToggle is null) return;
        FitWorkspace();
        if (railColumn.Width.Value > 0) UpdateRail();
        if (workspaceKey?.Shelf == true) UpdateShelf();
        if (HasToolHeading) UpdateToolHeading();
    }

    /// The page is a plane of its own beside the rail. Liquid has none, over the glass or on a solid ground: the views lie
    /// on their cards there, and the window's rim is the only line round them.
    private bool PageShown => workspaceKey?.Sheet == true && !UiStyle.Liquid;

    private void PaintWorkspace() => SheetPaint.Page(workspaceBack, workspacePage, workspaceGlass, PageShown);

    private void FitWorkspace(bool force = false)
    {
        if (railToggle is null) return;
        double width = workspace.ActualWidth > 0 ? workspace.ActualWidth : Width / Theme.Scale;
        double height = workspace.ActualHeight > 0 ? workspace.ActualHeight : Height / Theme.Scale;
        if (!double.IsFinite(width) || !double.IsFinite(height)) return;
        bool wide = width >= WideThreshold && height >= 440;
        double room = SidebarWidth(width);
        // In a window too narrow for the rail its button widens that (MakeRoomForRail), on any screen wide enough.
        bool can = room > 0 || across >= SidebarFrom;
        double rail = Settings.Current.HomeSidebarHidden ? 0 : room;
        // Keep an identical viewport when edit mode starts. Otherwise the cards move as soon
        // as a handle is pressed and a saved width no longer matches the preview.
        bool shelf = wide && Mode == Mode.Root && (nextLine ?? box.Text).Length == 0 && height >= 520;
        if ((!shelf || HomeEditing) && showInsights) SetInsights(false);
        bool pages = shelf && HomeBook.Count > 1;
        bool hasChat = Features.On("chat");
        Mode? tool = wide && height >= 540 && Mode is not (Mode.Root or Mode.Chat or Mode.Form or Mode.Board) ? Mode : null;
        bool board = Mode == Mode.Board;
        // The home and quick AI share a baseline even on screens too small for the rail.
        bool sheet = can || tool is not null || wide && height >= 520 && Mode is (Mode.Root or Mode.Chat or Mode.Board);
        bool back = Mode != Mode.Root && (Mode != Mode.Chat || InComposer);
        var next = (Rail: rail, Can: can, Shelf: shelf, Sheet: sheet, Pages: pages, Pinned, Chat: hasChat, Edit: HomeEditing && panel is null, Tool: tool, Back: back, Board: board, Theme: Theme.Changes, Lang: Lang.Code);
        if (revealRail.Running && (force || workspaceKey != next || slidingHome != AtHome || showInsights)) FinishRail();
        if (!force && workspaceKey == next) return;
        var previous = workspaceKey;
        workspaceKey = next;
        railColumn.Width = new GridLength(rail);
        railHost.Width = room;
        railHost.Visibility = rail > 0 || railVisible.HasValue && room > 0 ? Visibility.Visible : Visibility.Collapsed;
        railHost.IsEnabled = railHost.IsHitTestVisible = rail > 0;
        if (!next.Can && railToggle.IsKeyboardFocused) FocusBox();
        railToggle.IsEnabled = next.Can;
        railToggle.Margin = new Thickness(LauncherSpace.Side - (BarButtonSize - BarGlyph) / 2, RailHeaderTop, 0, 0);
        railToggle.Visibility = next.Can ? Visibility.Visible : Visibility.Collapsed;
        string action = rail > 0 ? Tr("사이드바 숨기기", "Hide sidebar") : Tr("사이드바 표시", "Show sidebar");
        railToggle.ToolTip = action;
        AutomationProperties.SetName(railToggle, action);
        if ((previous?.Rail > 0) != (rail > 0)) InvokeBorder.Toggled(railToggle, rail > 0);
        PaintWorkspace();
        double rim = Math.Max(0, Radii.Window - 1);
        workspaceBack.CornerRadius = new CornerRadius(rim);
        double inset = sheet ? PageInset : 0;
        layout.Margin = new Thickness(rail > 0 ? RailLine : inset, inset, inset, inset);
        AlignPast();
        if (inset > 0)
        {
            // Nothing of it is drawn (PageShown). It keeps its place and corners for what goes by them: a slide of the
            // rail, a board's corners and the cut for the earlier conversations.
            workspacePage.Child = null;
            workspacePage.CornerRadius = new CornerRadius(12);
            workspacePage.Margin = new Thickness(rail > 0 ? 0 : inset - 1, inset - 1, inset - 1, inset - 1);
        }
        else
        {
            // The window already draws the three outside edges. Only the rail needs
            // a divider; a SmoothBorder would stroke all four sides.
            double inner = rail > 0 ? Radii.Card.TopLeft : rim;
            workspacePage.CornerRadius = new CornerRadius(inner, rim, rim, inner);
            workspacePage.Margin = default;
            railDivider.BorderBrush = Theme.P.Line;
            // no wider than its corners: cut (Launcher.PastEdge.cs), it is drawn through a layer as large as itself
            railDivider.CornerRadius = new CornerRadius(inner, 0, 0, inner);
            railDivider.Width = inner + RailLine;
            workspacePage.Child = rail > 0 ? railDivider : null;
        }
        if (HomeEditing && previous?.Shelf != shelf) ChromeAnew();
        if (!shelf && previous?.Shelf != true && tool is null && previous?.Tool is null && !board && previous?.Board != true)
        {
            LaySearchLine();
            return;
        }

        var rows = layout.RowDefinitions;
        if (!shelf)
        {
            shelfHost.Visibility = Visibility.Collapsed;
            if (homeShortcuts is not null) ShowCornerAction(homeShortcuts, false);
            if (previous?.Shelf == true) PageNames();
        }
        ShowBoardView(board);
        toolHeading.Visibility = tool is not null ? Visibility.Visible : Visibility.Collapsed;
        if (tool is null && previous?.Tool is not null)
        {
            bar.MaxWidth = double.PositiveInfinity;
            chip.Visibility = chipText.Text.Length == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
        if (tool is not null) LayToolHeading();
        else if (board) LayBoard();
        else
        {
            rows[0].Height = new GridLength(BarHeight);
            rows[1].Height = rows[3].Height = new GridLength(RuleHeight);
            rows[4].Height = new GridLength(FootHeight);
            bar.VerticalAlignment = VerticalAlignment.Stretch;
            bar.Height = double.NaN;
            searchRule.Visibility = footLine.Visibility = foot.Visibility = Visibility.Visible;
            cornerPiece.Visibility = EditShelf || EditsInside ? Visibility.Collapsed : Visibility.Visible;
            body.Margin = default;
            lineHint.ClearValue(TextOptions.TextFormattingModeProperty);
            lineHint.FontWeight = Theme.Regular;
            LayBands();
        }
    }
}
