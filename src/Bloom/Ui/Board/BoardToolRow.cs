using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui.Board;

/// The row at the board's foot: every tool with its name, one press each, then AI and 팀원, which open the chat column
/// on their conversation. Over the chosen tool lies the strip of what it draws with (BoardToolOptions), over 카드 the
/// drawer of card kinds (BoardCardDrawer). When the board is too narrow for the names they go; when it is narrower
/// still the buttons draw closer, so no tool is ever out of reach. In the document view AI and 팀원 stand alone at the
/// right.
internal sealed class BoardToolRow : Grid, IStyled, IDisposable
{
    private const double RowHeight = 52, NarrowHeight = 38;

    /// The row's distance from the board's bottom edge, and the least at its sides.
    private const double EdgeRoom = 14;

    /// The gap between the row and what opens over it.
    private const double OverGap = 10;

    /// The band along the board's bottom edge the row takes, with a gap above it: what floats over the board stays
    /// above it.
    internal static double BottomReserve => EdgeRoom + RowHeight + Above;

    private const double Above = 12;

    private const double SidePad = 5, WideGap = 2, NarrowGap = 1, WideDivider = 13, NarrowDivider = 7;

    /// The least and most a button is wide in a row without names.
    private const double NarrowCellMin = 20, NarrowCellMax = 30;

    private const double IconSize = 16;
    private const char PeopleGlyph = '\uE716';
    private const string PlusIcon = "M9,3.5 V14.5 M3.5,9 H14.5";

    private readonly BoardUiState state;
    private readonly BoardCardMaker maker;
    private readonly BoardToolOptions options;
    private readonly BoardCardDrawer drawer;
    private readonly PickerMenu labResults = new(BoardLabResults.ListWidth);
    private readonly SmoothBorder bar;
    private readonly StackPanel cells = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly Dictionary<BoardTool, BoardToolButton> tools = [];
    private readonly List<UIElement> boardOnly = [];
    private readonly List<BoardToolButton> buttons = [];
    private readonly List<SmoothBorder> dividers = [];
    private readonly BoardToolButton cardButton;
    private readonly BoardToolButton aiButton;
    private readonly BoardToolButton teamButton;
    private BoardTool lastShape = BoardTool.Rect;
    private bool disposed;

    public BoardToolRow(BoardUiState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        maker = new BoardCardMaker(state);
        Background = null; // the board under its empty parts takes the mouse

        cardButton = new BoardToolButton(Tr("카드", "Card"), Tr("새 카드", "New card"), BoardToolButton.Drawn(PlusIcon, false), ToggleDrawer);
        foreach (var group in BoardToolSpec.Groups())
        {
            if (cells.Children.Count > 0) AddDivider();
            foreach (var spec in group)
            {
                var tool = spec.Tool;
                var button = new BoardToolButton(spec.Name, tool == BoardTool.Rect ? ShapeTip() : spec.Tip, BoardToolButton.Drawn(spec.Icon, spec.Filled), () => Pick(tool), spec.Filled);
                tools[tool] = button;
                Add(button, board: true);
                if (tool == BoardTool.Sticky) Add(cardButton, board: true);
            }
        }
        AddDivider();
        aiButton = new BoardToolButton("AI", Tr("보드 AI와 대화", "Chat with the board AI"), Theme.Sparkle(IconSize, Theme.P.TextDim), () => state.ToggleChat(BoardChatTab.Ai), filled: true);
        teamButton = new BoardToolButton(Tr("팀원", "Team"), Tr("팀원과 대화", "Chat with your team"), Theme.Glyph(PeopleGlyph, IconSize, Theme.P.TextDim), () => state.ToggleChat(BoardChatTab.Team));
        Add(aiButton, board: false);
        Add(teamButton, board: false);

        bar = new SmoothBorder
        {
            Role = () => Radii.Menu,
            Height = RowHeight,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(SidePad - 1, 0, SidePad - 1, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Child = cells,
        };
        const double over = EdgeRoom + RowHeight + OverGap;
        options = new BoardToolOptions(state) { Margin = new Thickness(0, 0, 0, over) };
        drawer = new BoardCardDrawer(maker, OpenLabResults, () => SetDrawer(false)) { Margin = new Thickness(EdgeRoom, 0, EdgeRoom, over) };
        OutsidePress.Closes(drawer, CloseDrawer, OutsideClick.GoesOn, cardButton.Face);
        Children.Add(options);
        Children.Add(drawer);
        Children.Add(bar);

        state.ToolChanged += OnToolChanged;
        state.InkChanged += SyncInks;
        state.UiModeChanged += SyncMode;
        state.UnreadChanged += SyncUnread;
        SizeChanged += OnSized;
        options.SizeChanged += OnPieceSized;
        bar.SizeChanged += OnPieceSized;
        Restyle();
        SyncMode();
        SyncUnread();
    }

    public bool DrawerOpen => drawer.Visibility == Visibility.Visible;

    public bool HandleKey(Key key) => labResults.IsOpen && labResults.HandleKey(key);

    /// The tool a key picks (null: none): the letters of the row's tools.
    public static BoardTool? ToolOf(Key key) =>
        KeyTools.TryGetValue(key, out var tool) ? tool : null;

    private static readonly Dictionary<Key, BoardTool> KeyTools =
        BoardToolSpec.Groups().SelectMany(g => g).Where(s => s.Key != Key.None).ToDictionary(s => s.Key, s => s.Tool);

    public void CloseDrawer() => SetDrawer(false);

    public void Restyle()
    {
        BoardPanelKit.PaintFloating(bar);
        foreach (var button in buttons) button.Paint();
        foreach (var divider in dividers) divider.Background = Theme.P.Line;
        SyncInks();
        StandBar();
        FitRoom();
    }

    /// The row in the middle of the board's foot, or in the document view at its right.
    private void StandBar()
    {
        bool board = state.ViewMode == BoardViewMode.Board;
        bar.HorizontalAlignment = board ? HorizontalAlignment.Center : HorizontalAlignment.Right;
        bar.Margin = new Thickness(board ? 0 : EdgeRoom, 0, board ? 0 : EdgeRoom, EdgeRoom);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        labResults.Close();
        options.Dispose();
        state.ToolChanged -= OnToolChanged;
        state.InkChanged -= SyncInks;
        state.UiModeChanged -= SyncMode;
        state.UnreadChanged -= SyncUnread;
        SizeChanged -= OnSized;
        options.SizeChanged -= OnPieceSized;
        bar.SizeChanged -= OnPieceSized;
    }

    private static string ShapeTip() => Tr("도형 (사각형, 원, 화살표, 선)", "Shapes (rect, ellipse, arrow, line)");

    private void Add(BoardToolButton button, bool board)
    {
        buttons.Add(button);
        cells.Children.Add(button.Face);
        if (board) boardOnly.Add(button.Face);
    }

    private void AddDivider()
    {
        var line = new SmoothBorder { Width = 1, VerticalAlignment = VerticalAlignment.Center };
        dividers.Add(line);
        cells.Children.Add(line);
        boardOnly.Add(line);
    }

    // ── what is on ──────────────────────────────────────────────────────────────────────────────

    private void Pick(BoardTool tool)
    {
        SetDrawer(false);
        state.SetTool(tool == BoardTool.Rect ? lastShape : tool);
    }

    private void OnToolChanged()
    {
        if (BoardToolSpec.IsShape(state.Tool)) lastShape = state.Tool;
        SetDrawer(false);
        SyncLit();
        PlaceOptions();
    }

    private void SyncLit()
    {
        bool open = DrawerOpen;
        foreach (var (tool, button) in tools)
            button.SetLit(!open && (tool == BoardTool.Rect ? BoardToolSpec.IsShape(state.Tool) : state.Tool == tool));
        cardButton.SetLit(open);
        aiButton.SetLit(state.ChatOpen && state.ChatTab == BoardChatTab.Ai);
        teamButton.SetLit(state.ChatOpen && state.ChatTab == BoardChatTab.Team);
    }

    private void SyncInks()
    {
        tools[BoardTool.Pen].SetInk(BoardInks.Brush(state.StrokeHexOf(BoardTool.Pen)));
        tools[BoardTool.Highlighter].SetInk(BoardInks.Brush(state.StrokeHexOf(BoardTool.Highlighter)));
        tools[BoardTool.Rect].SetInk(BoardInks.Brush(state.StrokeHexOf(BoardTool.Rect)));
        tools[BoardTool.Sticky].SetInk(BoardPanelKit.Frozen(BoardInks.Tint(state.ActiveStickyColor)));
    }

    private void SyncUnread()
    {
        aiButton.SetBadge(state.UnreadOf(BoardChatTab.Ai));
        teamButton.SetBadge(state.UnreadOf(BoardChatTab.Team));
    }

    private void SyncMode()
    {
        bool board = state.ViewMode == BoardViewMode.Board;
        if (!board) SetDrawer(false);
        foreach (var piece in boardOnly) piece.Visibility = board ? Visibility.Visible : Visibility.Collapsed;
        StandBar();
        SyncLit();
        FitRoom();
    }

    // ── the drawer ──────────────────────────────────────────────────────────────────────────────

    private void ToggleDrawer() => SetDrawer(!DrawerOpen);

    private void SetDrawer(bool open)
    {
        if (open == DrawerOpen) return;
        if (open) drawer.Open(ActualWidth - (EdgeRoom * 2));
        else drawer.Visibility = Visibility.Collapsed;
        SyncLit();
        PlaceOptions();
    }

    /// The finished lab sessions over the 카드 button; the one picked goes to the middle of the view.
    private void OpenLabResults() => labResults.Open(BoardLabResults.Items(state, maker.Center), cardButton.Face, above: true);

    /// QA: how wide the row is of itself, and drawn.
    internal string WidthForQa => $"{bar.DesiredSize.Width:0} of {ActualWidth:0}";

    /// QA: the drawer shown.
    internal void OpenDrawerForQa() => SetDrawer(true);

    // ── the room ────────────────────────────────────────────────────────────────────────────────

    private void OnSized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) FitRoom();
    }

    private void OnPieceSized(object sender, SizeChangedEventArgs e) => PlaceOptions();

    private void FitRoom()
    {
        if (disposed || ActualWidth < 1) return;
        double room = ActualWidth - (EdgeRoom * 2) - (SidePad * 2);
        bool board = state.ViewMode == BoardViewMode.Board;
        int divided = board ? dividers.Count : 0;
        int count = board ? buttons.Count : 2;
        bool narrow = room < (count * BoardToolButton.Wide) + ((count - 1) * WideGap) + (divided * (WideDivider + WideGap));
        double gap = narrow ? NarrowGap : WideGap;
        double divider = narrow ? NarrowDivider : WideDivider;
        double lines = divided * (divider + gap);
        double cell = Math.Clamp(Math.Floor((room - lines - ((count - 1) * gap)) / count), NarrowCellMin, NarrowCellMax);

        foreach (var button in buttons)
        {
            button.SetNarrow(narrow ? cell : null);
            button.Face.Margin = new Thickness(0, 0, ReferenceEquals(button, teamButton) ? 0 : gap, 0);
        }
        foreach (var line in dividers)
        {
            line.Height = narrow ? 18 : 24;
            double side = (divider - 1) / 2;
            line.Margin = new Thickness(side, 0, side + gap, 0);
        }
        bar.Height = narrow ? NarrowHeight : RowHeight;
        double over = EdgeRoom + bar.Height + OverGap;
        options.Margin = options.Margin with { Bottom = over };
        drawer.Margin = drawer.Margin with { Bottom = over };
        options.MaxWidth = Math.Max(1, ActualWidth - (EdgeRoom * 2));
        if (DrawerOpen) drawer.FitTo(ActualWidth - (EdgeRoom * 2));
        PlaceOptions();
    }

    /// The strip over the chosen tool, its middle at the tool's as far as the board's edges let it.
    private void PlaceOptions()
    {
        if (disposed) return;
        bool shown = state.ViewMode == BoardViewMode.Board && !DrawerOpen;
        options.Opacity = shown ? 1 : 0;
        options.IsHitTestVisible = shown;
        if (options.Visibility != Visibility.Visible || !tools.TryGetValue(BoardToolSpec.IsShape(state.Tool) ? BoardTool.Rect : state.Tool, out var button)) return;
        if (!button.Face.IsDescendantOf(this) || button.Face.ActualWidth < 1) return;
        double middle = button.Face.TransformToAncestor(this).Transform(new Point(button.Face.ActualWidth / 2, 0)).X;
        double left = Math.Round(Math.Clamp(middle - (options.ActualWidth / 2), EdgeRoom, Math.Max(EdgeRoom, ActualWidth - options.ActualWidth - EdgeRoom)));
        if (options.Margin.Left != left) options.Margin = new Thickness(left, 0, 0, options.Margin.Bottom);
    }
}
