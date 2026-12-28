using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using System.Windows.Shell;
using Bloom.Board.App;
using Bloom.Board.Host;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The head over the open board: its name (a click edits it), 보드 | 문서, undo and redo, and at the right the zoom with
/// 맞춤, 공유 and 더보기. The window lays its own buttons over the head's ends, and LeadRoom and TailRoom keep clear of
/// them. When the room gets short 공유 loses its word and 맞춤 stays in the zoom's menu, then undo and redo move into
/// 더보기.
internal sealed class BoardHeaderBar : Grid, IStyled, IDisposable
{
    /// The head's height, which the window's buttons and the side's head stand in the middle of.
    public const double BarHeight = 60;

    private const char ShareGlyph = '\uE72D';
    private const char MoreGlyph = '\uE712';
    private const double TitleSize = 21, TitleLine = 30, TitleHeight = 36, TitlePad = 8, TitleMax = 280, TitleMin = 48;
    private const double IconSide = 28, ButtonHeight = 30, WordSize = 13, UndoGap = 12;
    private const double LeadPad = 20, TailPad = 10;

    /// The room between the window's buttons under which things step back (Crowding).
    private const double ShortRoom = 590, TightRoom = 500;

    private enum Crowding
    {
        None,
        Short,
        Tight,
    }

    private readonly BoardUiState state;
    private readonly BoardHeaderActions actions;

    private readonly StackPanel left;
    private readonly StackPanel right;
    private readonly InvokeBorder titleDisplay;
    private readonly TextBlock titleText;
    private readonly SmoothBorder titleEditorWrap;
    private readonly TextBox titleBox;

    /// 보드 | 문서, and the choice it shows.
    private readonly Segmented viewSwitch;
    private string shownView;

    private readonly SmoothBorder undoButton;
    private readonly SmoothBorder redoButton;

    private readonly StackPanel zoomGroup;
    private readonly SmoothBorder zoomButton;
    private readonly TextBlock zoomText;
    private readonly PartLine zoomDivider;
    private readonly SmoothBorder fitButton;
    private readonly SmoothBorder shareButton;
    private readonly Ellipse shareDot;
    private readonly TextBlock shareGlyph;
    private readonly TextBlock shareLabel;
    private readonly SmoothBorder pendingBadge;
    private readonly TextBlock pendingBadgeText;
    private readonly SmoothBorder moreButton;

    private readonly PopupMenu moreMenu = new();
    private readonly PopupMenu zoomMenu = new();

    private double tailRoom;
    private int shownPercent = -1;
    private Crowding crowding;
    private bool editingTitle, titleByKeyboard;
    private bool disposed;

    /// What opens and closes the share card.
    public FrameworkElement ShareButton => shareButton;

    public BoardHeaderBar(BoardUiState state, BoardHeaderActions actions)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(actions);
        this.state = state;
        this.actions = actions;

        Height = BarHeight;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        left = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        titleText = TutorialParts.Lines(Theme.T(DisplayTitle(), TitleSize, Theme.P.Text, Theme.Semi), TitleLine);
        titleText.MaxWidth = TitleMax;
        titleDisplay = new InvokeBorder(BeginTitleEdit)
        {
            Role = () => Radii.Control(TitleHeight),
            Height = TitleHeight,
            Padding = new Thickness(TitlePad, 0, TitlePad, 0),
            ToolTip = Tr("이름 바꾸기", "Rename"),
            Child = titleText,
            VerticalAlignment = VerticalAlignment.Center,
        };
        titleDisplay.TakePointer(plane: true);
        titleDisplay.TakeKeyboard();
        WindowChrome.SetIsHitTestVisibleInChrome(titleDisplay, true);
        left.Children.Add(titleDisplay);

        titleBox = BoardPanelKit.TextInput("", multiline: false);
        titleBox.FontSize = TitleSize;
        titleBox.FontWeight = Theme.Semi;
        titleBox.MinWidth = 110;
        titleBox.MaxWidth = TitleMax;
        AutomationProperties.SetName(titleBox, Tr("보드 이름", "Board name"));
        titleBox.KeyDown += OnTitleKeyDown;
        titleBox.LostKeyboardFocus += (_, _) => CommitTitleEdit();
        titleEditorWrap = BoardPanelKit.Well(titleBox);
        titleEditorWrap.Height = TitleHeight;
        double pad = TitlePad - titleEditorWrap.BorderThickness.Left; // the words stay where they were
        titleEditorWrap.Padding = new Thickness(pad, 0, pad, 0);
        titleEditorWrap.VerticalAlignment = VerticalAlignment.Center;
        titleEditorWrap.Visibility = Visibility.Collapsed;
        WindowChrome.SetIsHitTestVisibleInChrome(titleEditorWrap, true);
        OutsidePress.Closes(titleEditorWrap, CommitTitleEdit, OutsideClick.GoesFirst);
        left.Children.Add(titleEditorWrap);

        shownView = WantedView;
        viewSwitch = MakeSwitch();
        left.Children.Add(viewSwitch);

        undoButton = Icon(G.Undo, Tr("실행 취소 (Ctrl+Z)", "Undo (Ctrl+Z)"), () => state.Undo());
        undoButton.Margin = new Thickness(UndoGap, 0, 0, 0);
        redoButton = Icon(G.Redo, Tr("다시 실행 (Ctrl+Y)", "Redo (Ctrl+Y)"), () => state.Redo());
        left.Children.Add(undoButton);
        left.Children.Add(redoButton);
        Children.Add(left);

        right = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        zoomText = Theme.Label("", WordSize, Theme.P.TextDim, inBorder: true);
        zoomText.MinWidth = 33; // two and three figures alike: nothing beside it moves while the board is zoomed
        zoomText.TextAlignment = TextAlignment.Right;
        var chevron = Theme.Glyph(G.ChevronDown, 9, Theme.P.TextFaint);
        chevron.Margin = new Thickness(8, 1, 0, 0);
        zoomButton = Words(Tr("확대와 축소", "Zoom"), OpenZoomMenu, zoomText, chevron);
        zoomDivider = new PartLine(upright: true) { Height = 20, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(5, 0, 5, 0) };
        fitButton = Words(Tr("보드 전체 맞춤 (Ctrl+1)", "Fit the whole board (Ctrl+1)"), actions.FitView, Theme.Label(Tr("맞춤", "Fit"), WordSize, Theme.P.TextDim, inBorder: true));
        zoomGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
        zoomGroup.Children.Add(zoomButton);
        zoomGroup.Children.Add(zoomDivider);
        zoomGroup.Children.Add(fitButton);
        right.Children.Add(zoomGroup);

        shareDot = new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = Theme.P.Ok,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(0, 0, 7, 0),
            Visibility = Visibility.Collapsed,
        };
        shareGlyph = Theme.Glyph(ShareGlyph, 13, Theme.P.Text);
        shareLabel = Theme.Label(Tr("공유", "Share"), WordSize, Theme.P.Text, inBorder: true);
        shareLabel.Margin = new Thickness(7, 0, 0, 0);
        pendingBadgeText = Theme.Label("", 12, Theme.P.MainInk, Theme.Semi, inBorder: true);
        pendingBadge = new SmoothBorder
        {
            Role = () => Radii.Control(18),
            Height = 18,
            MinWidth = 18,
            Padding = new Thickness(5, 0, 5, 0),
            Margin = new Thickness(6, 0, 0, 0),
            Background = Theme.P.Main,
            VerticalAlignment = VerticalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = pendingBadgeText,
        };
        var shareRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        shareRow.Children.Add(shareDot);
        shareRow.Children.Add(shareGlyph);
        shareRow.Children.Add(shareLabel);
        shareRow.Children.Add(pendingBadge);
        Action toggleShare = () => state.SetSharePopoverOpen(!state.SharePopoverOpen);
        var share = new InvokeBorder(toggleShare)
        {
            Role = () => Radii.Control(ButtonHeight),
            Height = ButtonHeight,
            Padding = new Thickness(12, 0, 13, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = shareRow,
        };
        shareButton = share;
        AutomationProperties.SetName(share, Tr("공유", "Share"));
        ButtonPress.On(share, PaintShareButton);
        share.TakePointer();
        share.TakeKeyboard();
        WindowChrome.SetIsHitTestVisibleInChrome(share, true);
        right.Children.Add(share);

        moreButton = Icon(MoreGlyph, Tr("더보기", "More"), OpenMoreMenu);
        right.Children.Add(moreButton);
        SetColumn(right, 1);
        Children.Add(right);

        state.SnapshotChanged += SyncAll;
        state.UiModeChanged += SyncAll;
        state.ViewportChanged += SyncZoom;
        state.Manager.ShareStatusChanged += OnShareStatusChanged;
        state.Manager.SharePeersChanged += OnSharePeersChanged;
        SizeChanged += OnSized;
        right.SizeChanged += OnSized;

        moreButton.Margin = new Thickness(4, 0, 0, 0);
        SetRoom(0);
        SyncAll();
    }

    private string WantedView => state.ViewMode == BoardViewMode.Document ? "document" : "board";

    /// 보드 | 문서.
    private Segmented MakeSwitch()
    {
        (string Key, string Words)[] views = [("board", Tr("보드", "Board")), ("document", Tr("문서", "Document"))];
        void Pick(string view)
        {
            shownView = view;
            state.SetViewMode(view == "document" ? BoardViewMode.Document : BoardViewMode.Board);
        }
        var made = new Segmented(views, shownView, form: SegmentedForm.Well) { Margin = new Thickness(8, 0, 0, 0) };
        made.TakeKeyboard(arrows: true);
        made.Picked += Pick;
        WindowChrome.SetIsHitTestVisibleInChrome(made, true);
        return made;
    }

    /// The window's own buttons take this much of the head's right end.
    public void SetRoom(double room)
    {
        tailRoom = room;
        left.Margin = new Thickness(LeadPad, 0, 8, 0);
        right.Margin = new Thickness(0, 0, TailPad + room, 0);
        FitRoom();
    }

    public bool HandleKey(Key key)
    {
        if (zoomMenu.IsOpen) return zoomMenu.HandleKey(key);
        if (moreMenu.IsOpen) return moreMenu.HandleKey(key);
        return false;
    }

    /// Writes a title still being typed (the window closes).
    public void CommitPendingEdit()
    {
        if (!disposed) CommitTitleEdit();
    }

    public void Restyle()
    {
        moreButton.Restyle();
        viewSwitch.Restyle();
        SyncAll();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        moreMenu.Close();
        zoomMenu.Close();
        SizeChanged -= OnSized;
        right.SizeChanged -= OnSized;
        state.SnapshotChanged -= SyncAll;
        state.UiModeChanged -= SyncAll;
        state.ViewportChanged -= SyncZoom;
        state.Manager.ShareStatusChanged -= OnShareStatusChanged;
        state.Manager.SharePeersChanged -= OnSharePeersChanged;
    }

    private void OnShareStatusChanged(BoardShareStatus status) => SyncSoon(status.BoardId);

    private void OnSharePeersChanged(BoardSharePeers peers) => SyncSoon(peers.BoardId);

    private void SyncSoon(string boardId)
    {
        if (disposed || boardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!disposed) SyncAll();
        });
    }

    private void SyncAll()
    {
        if (!editingTitle) titleText.Text = DisplayTitle();

        if (shownView != WantedView)
        {
            shownView = WantedView;
            viewSwitch.Set(shownView);
        }

        BoardPanelKit.SetEnabled(undoButton, state.Session.History.CanUndo);
        BoardPanelKit.SetEnabled(redoButton, state.Session.History.CanRedo);
        PaintShareButton(shareButton.IsMouseOver);
        SyncZoom();
        FitRoom();
    }

    private void SyncZoom()
    {
        int percent = (int)Math.Round(state.Viewport.Zoom * 100);
        if (percent == shownPercent) return;
        shownPercent = percent;
        zoomText.Text = percent.ToString(CultureInfo.InvariantCulture) + "%";
    }

    // ── the room ────────────────────────────────────────────────────────────────────────────────

    private void OnSized(object sender, SizeChangedEventArgs e)
    {
        if (e.WidthChanged) FitRoom();
    }

    /// What steps back at this width, and the name cut to what is left between the two groups.
    private void FitRoom()
    {
        if (disposed || ActualWidth < 1) return;
        double room = ActualWidth - tailRoom;
        crowding = room < TightRoom ? Crowding.Tight : room < ShortRoom ? Crowding.Short : Crowding.None;
        bool board = state.ViewMode == BoardViewMode.Board;
        zoomGroup.Visibility = board ? Visibility.Visible : Visibility.Collapsed;
        fitButton.Visibility = zoomDivider.Visibility = crowding == Crowding.None ? Visibility.Visible : Visibility.Collapsed;
        shareLabel.Visibility = crowding == Crowding.None ? Visibility.Visible : Visibility.Collapsed;
        undoButton.Visibility = redoButton.Visibility = crowding == Crowding.Tight ? Visibility.Collapsed : Visibility.Visible;

        double beside = viewSwitch.DesiredSize.Width + (crowding == Crowding.Tight ? 0 : (IconSide * 2) + UndoGap);
        double free = ActualWidth - left.Margin.Left - left.Margin.Right - right.ActualWidth - right.Margin.Right - beside - titleDisplay.Padding.Left - titleDisplay.Padding.Right;
        double max = Math.Round(Math.Clamp(free, TitleMin, TitleMax));
        if (titleText.MaxWidth != max) titleText.MaxWidth = max;
    }

    // ── the name ────────────────────────────────────────────────────────────────────────────────

    private string DisplayTitle()
    {
        string raw = state.Doc.Meta.Title?.Trim() ?? "";
        return raw.Length > 0 ? raw : Tr("이름 없는 보드", "Untitled Board");
    }

    public void BeginTitleEdit()
    {
        if (editingTitle) return;
        editingTitle = true;
        titleByKeyboard = titleDisplay.IsKeyboardFocused;
        titleBox.Text = state.Doc.Meta.Title ?? "";
        titleDisplay.Visibility = Visibility.Collapsed;
        titleEditorWrap.Visibility = Visibility.Visible;
        titleBox.Focus();
        Keyboard.Focus(titleBox);
        titleBox.SelectAll();
    }

    private void OnTitleKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter) CommitTitleEdit();
        else if (e.Key == Key.Escape) CancelTitleEdit();
        else return;
        if (titleByKeyboard) titleDisplay.Focus(); // back where the keyboard was
        e.Handled = true;
    }

    private void CommitTitleEdit()
    {
        if (!editingTitle) return;
        editingTitle = false;
        string next = titleBox.Text.Trim();
        titleEditorWrap.Visibility = Visibility.Collapsed;
        titleDisplay.Visibility = Visibility.Visible;
        string current = (state.Doc.Meta.Title ?? "").Trim();
        if (next.Length > 0 && !string.Equals(next, current, StringComparison.Ordinal))
            state.ApplyOps([state.Session.Ops.SetTitle(next)]);
        titleText.Text = DisplayTitle();
    }

    private void CancelTitleEdit()
    {
        if (!editingTitle) return;
        editingTitle = false;
        titleEditorWrap.Visibility = Visibility.Collapsed;
        titleDisplay.Visibility = Visibility.Visible;
        titleText.Text = DisplayTitle();
    }

    // ── 공유 ────────────────────────────────────────────────────────────────────────────────────

    private void PaintShareButton(bool hover)
    {
        BoardHostProcess? share = state.Manager.GetShare(state.BoardId);
        bool live = share is { State: BoardShareState.Live or BoardShareState.Starting };
        int pending = share?.Peers.Count(p => p.State == AdmissionState.Pending) ?? 0;

        shareDot.Visibility = live ? Visibility.Visible : Visibility.Collapsed;
        shareDot.Fill = share?.State == BoardShareState.Starting ? Theme.P.Warn : Theme.P.Accent;
        pendingBadgeText.Text = pending.ToString(CultureInfo.InvariantCulture);
        pendingBadge.Visibility = pending > 0 ? Visibility.Visible : Visibility.Collapsed;
        shareButton.ToolTip = ShareTip(share);

        bool held = hover || state.SharePopoverOpen;
        if (!FramePiece.Dress(shareButton, held)) shareButton.Background = held ? Theme.P.BtnHover : Theme.P.Tile;
    }

    private static string ShareTip(BoardHostProcess? share)
    {
        if (share is not { IsLive: true }) return Tr("보드 공유와 대기실", "Share the board and see who is waiting");
        var here = share.Peers.Where(p => p.State == AdmissionState.Approved).Select(p => p.Nick).ToList();
        return here.Count == 0 ? Tr("공유 중입니다", "Sharing") : Tr("함께 보는 사람 ", "Here now ") + string.Join(", ", here);
    }

    // ── the menus ───────────────────────────────────────────────────────────────────────────────

    private void OpenZoomMenu()
    {
        const double Step = 1.25;
        double zoom = state.Viewport.Zoom;
        zoomMenu.Open(
        [
            new() { Title = Tr("확대", "Zoom in"), Run = () => actions.ZoomTo(zoom * Step) },
            new() { Title = Tr("축소", "Zoom out"), Run = () => actions.ZoomTo(zoom / Step) },
            new() { Title = "" },
            new() { Title = Tr("100%로 보기", "Zoom to 100%"), Note = "Ctrl+0", Run = () => actions.ZoomTo(1) },
            new() { Title = Tr("보드 전체 맞춤", "Fit the whole board"), Note = "Ctrl+1", Run = actions.FitView },
        ], zoomButton);
    }

    private void OpenMoreMenu()
    {
        var items = new List<ActionItem>();
        if (crowding == Crowding.Tight)
        {
            items.Add(new() { Glyph = G.Undo, Title = Tr("실행 취소", "Undo"), Run = () => state.Undo() });
            items.Add(new() { Glyph = G.Redo, Title = Tr("다시 실행", "Redo"), Run = () => state.Redo() });
            items.Add(new() { Title = "" });
        }
        items.Add(new()
        {
            Glyph = state.ShowMarkup ? G.Hide : G.View,
            Title = state.ShowMarkup ? Tr("그림과 코멘트 숨기기", "Hide drawings and comments") : Tr("그림과 코멘트 보이기", "Show drawings and comments"),
            Run = () => state.SetShowMarkup(!state.ShowMarkup),
        });
        items.Add(new() { Title = "" });
        items.Add(new() { Glyph = G.Add, Title = Tr("새 보드", "New board"), Run = actions.NewBoard });
        items.Add(new() { Glyph = G.Save, Title = Tr("파일로 내보내기", "Export to a file"), Run = actions.Export });
        items.Add(new() { Glyph = G.Import, Title = Tr("파일에서 불러오기", "Import from a file"), Run = actions.Import });
        items.Add(new() { Glyph = G.Folder, Title = Tr("폴더 열기", "Open folder"), Run = actions.OpenFolder });
        moreMenu.Open(items, moreButton);
    }

    // ── the pieces ──────────────────────────────────────────────────────────────────────────────

    /// A button of the head with an icon alone; the head is the band that drags the window, so its buttons are told apart.
    private static SmoothBorder Icon(char glyph, string tip, Action click)
    {
        var button = BoardPanelKit.IconButton(glyph, tip, click, IconSide);
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        return button;
    }

    /// Bare words that press: lit only under the pointer.
    private static SmoothBorder Words(string tip, Action click, params UIElement[] content)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        foreach (var piece in content) row.Children.Add(piece);
        var button = new InvokeBorder(click)
        {
            Role = () => Radii.Control(ButtonHeight),
            Height = ButtonHeight,
            Padding = new Thickness(9, 0, 9, 0),
            ToolTip = tip,
            VerticalAlignment = VerticalAlignment.Center,
            Child = row,
        };
        AutomationProperties.SetName(button, tip);
        button.TakePointer(plane: true);
        button.TakeKeyboard();
        WindowChrome.SetIsHitTestVisibleInChrome(button, true);
        return button;
    }
}
