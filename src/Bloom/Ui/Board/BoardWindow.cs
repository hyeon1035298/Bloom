using System;
using System.ComponentModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Mcp;
using Bloom.Board.WebViewer;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui.Board;

/// The window of Bloom Board: a room (BoardRoom) with the window's own buttons over the end of the board's head. A board
/// picked from the list takes the last one's place in the same window.
internal sealed class BoardWindow : Window, IStyled, IBoardPlace
{
    /// The window buttons at the top right, the last one this far from the edge.
    private const double ButtonsRight = 12;

    private const double ButtonsRoom = (WindowButtons.Wide * 3) + ButtonsRight;

    /// QA: new board windows open off-screen and unactivated (no foreground steal during automated captures).
    internal static bool OffScreenForQa;

    private readonly BoardManager manager;
    private readonly WindowCaption chrome;
    private readonly BoardRoom room;

    private bool closed;
    private bool askingToClose;
    private bool closeConfirmed;

    private BoardWindow(BoardManager manager, BoardPage page, Func<string> viewerHtmlProvider)
    {
        this.manager = manager;

        Width = 1280;
        Height = 820;
        MinWidth = 860;
        MinHeight = 560;
        ShowInTaskbar = true;
        ResizeMode = ResizeMode.CanResize;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Background = Theme.P.Solid;
        Shots.TrackIcon(this);

        if (OffScreenForQa)
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = -32000;
            Top = -32000;
            ShowActivated = false;
        }
        else
        {
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
        }

        // The page paints surfaces of its own: a stub takes the plate WindowCaption lays beside a sidebar.
        room = new BoardRoom(manager, this, page, viewerHtmlProvider, keepsFold: true);
        chrome = new WindowCaption(this, room, () => BoardHeaderBar.BarHeight);
        PlaceButtons();

        Content = room;
        Theme.Scaled(this, room);
        room.SetHead(0, ButtonsRoom);
        room.Share(Width / Theme.Scale); // the shares are right before the first layout: nothing moves after it shows

        manager.BoardClosed += OnBoardClosed;
        room.TitleChanged += SyncTitle;
        PreviewKeyDown += OnPreviewKeyDown;
        PreviewMouseDown += OnPreviewMouseDown;
        Theme.Changed += OnThemeChanged;
        Activated += OnActivated;
        Deactivated += OnDeactivated;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        SyncTitle();
        Restyle();
    }

    private void PlaceButtons()
    {
        chrome.Buttons.HorizontalAlignment = HorizontalAlignment.Right;
        chrome.Buttons.VerticalAlignment = VerticalAlignment.Top;
        chrome.Buttons.Margin = new Thickness(0, (BoardHeaderBar.BarHeight - WindowButtons.Tall) / 2, ButtonsRight, 0); // in the middle of the board's head
        Grid.SetColumnSpan(chrome.Buttons, 2);
        Panel.SetZIndex(chrome.Buttons, 3);
        room.Children.Add(chrome.Buttons);
    }

    // ── a place of the board ────────────────────────────────────────────────────────────────────

    public Window Window => this;

    public BoardRoom? Room => closed ? null : room;

    public bool KeepsBehind => false;

    public void SetAside(BoardPage page) => throw new NotSupportedException();

    public BoardPage? TakeBack(string boardId) => null;

    public BoardPage? GiveUp(string boardId) => null;

    public void CloseBoards()
    {
        if (!closed) Close();
    }

    private BoardPage Page => room.Page;

    public string ShownId => room.ShownId;

    public void ShowBoard(string boardId) => room.ShowBoard(boardId);

    public void NewBoard() => room.NewBoard();

    /// QA: 삭제 in a row's menu, done once the board is in the trash.
    internal Task DeleteForQaAsync(string boardId) => room.DeleteForQaAsync(boardId);

    /// QA: the tab at the left edge, or the side's chevron, pressed.
    internal void FoldSideForQa(bool fold)
    {
        if (fold) room.FoldSide();
        else room.UnfoldSide();
    }

    internal BoardWindowLayout SharesForQa => room.Shares;

    internal BoardUiState StateForQa => Page.State;

    internal WpfBoardSurface SurfaceForQa => Page.Surface;

    internal BoardDocumentView DocumentViewForQa => Page.DocumentView;

    internal BoardWorkCardFloat WorkCardForQa => Page.WorkCard;

    internal BoardImageLine PictureLineForQa => Page.PictureLine;

    internal BoardEmptyStart EmptyStartForQa => Page.EmptyStart;

    internal BoardChatColumn ChatForQa => Page.Chat;

    internal BoardToolRow ToolsForQa => Page.Tools;

    internal FrameworkElement ShareButtonForQa => Page.Head.ShareButton;

    internal BoardUiCards UiCardsForQa => Page.UiCards;

    internal BoardSide SideForQa => room.Side;

    internal IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// Shows a board: in the window that has it already, else in a new one (commands, deep links). A page the launcher
    /// has of it goes on in the new window as it is; `page`: the one the caller took out of there already.
    internal static BoardWindow Open(BoardManager manager, string boardId, Func<string>? viewerHtmlProvider = null, BoardPage? page = null)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentException.ThrowIfNullOrEmpty(boardId);
        if (BoardOwners.PlaceOf(boardId) is BoardWindow existing)
        {
            existing.BringForward();
            return existing;
        }

        // a share serves the real web viewer unless the caller (a test) brings a page of its own
        var html = viewerHtmlProvider ?? BoardWebViewerAssets.GetHtml;
        page ??= BoardOwners.GiveUp(boardId) ?? new BoardPage(manager, boardId, html);
        var window = new BoardWindow(manager, page, html);
        BoardOwners.Take(page, window);
        window.Show();
        window.BringForward();
        return window;
    }

    public void BringForward()
    {
        if (WindowState == WindowState.Minimized) Win32.ShowWindow(Handle, Win32.SW_RESTORE);
        if (OffScreenForQa) return;
        Unattended.Activate(this);
        Win32.ForceForeground(Handle);
    }

    /// How many board windows are open (QA: none left once a test closed its own).
    internal static int OpenCount => BoardOwners.Places.Count(p => p is BoardWindow);

    /// QA: every board let go, as a quit does.
    internal static void CloseAll() => BoardOwners.CloseAll();

    /// Brings a card into view and selects it (a picture Bloom Lens just sent).
    internal void FocusItem(string itemId) => Page.State.RequestFocusItem(itemId);

    public void Restyle()
    {
        if (closed) return;
        chrome.Apply();
        room.Restyle();
    }

    private void OnThemeChanged()
    {
        if (!closed) Restyle();
    }

    private void SyncTitle()
    {
        if (!closed) Title = Page.Title + " - Bloom";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e) => room.OnKey(e);

    private void OnPreviewMouseDown(object sender, MouseButtonEventArgs e) => room.OnPress(e);

    private void OnActivated(object? sender, EventArgs e) => room.Refresh();

    /// The window steps back: the board's small picture is brought up to date meanwhile.
    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (!closed) BoardCovers.Renew(manager, ShownId, Page.State.Doc.Meta.UpdatedAt);
    }

    // ── closing ─────────────────────────────────────────────────────────────────────────────────

    private void OnBoardClosed(string closedBoardId)
    {
        if (closed || closedBoardId != ShownId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!closed && closedBoardId == ShownId) Close();
        });
    }

    /// A board whose last edit could not be written keeps its window the first time (BoardPage.LetClose), brought to the
    /// front to be read: it may have been closed from the taskbar. A shared board is closed only once the user agrees to
    /// stop sharing it. That question is asked after this event, so a close that comes from elsewhere meanwhile (CloseAll,
    /// the board deleted) still goes through. CloseAll is asked nothing.
    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (BoardOwners.ClosingAll || !manager.IsOpen(ShownId)) return; // nothing left to write to, or to stop sharing
        if (!Page.LetClose())
        {
            e.Cancel = true;
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (!closed) BringForward();
            });
            return;
        }
        if (closeConfirmed || OffScreenForQa || !manager.IsShared(ShownId)) return;
        e.Cancel = true;
        if (askingToClose) return;
        askingToClose = true;
        _ = Dispatcher.BeginInvoke(new Action(AskToStopSharing));
    }

    private void AskToStopSharing()
    {
        try
        {
            if (closed) return;
            MessageBoxResult answer = ConfirmWindow.Ask(
                this,
                Tr("공유 중인 보드 닫기", "Close shared board"),
                Tr("공유를 중지하고 창을 닫습니다.", "Sharing stops and the window closes."),
                MessageBoxResult.Cancel,
                (Tr("공유 중지 후 닫기", "Stop sharing and close"), MessageBoxResult.OK, ButtonTone.Danger),
                (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain));
            if (answer != MessageBoxResult.OK || closed) return;
            closeConfirmed = true;
            Close();
        }
        finally
        {
            askingToClose = false;
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (closed) return;
        var last = Page;
        long updatedAt = last.State.Doc.Meta.UpdatedAt;
        room.Close();
        closed = true;
        BoardOwners.LetGo(last);

        Theme.Changed -= OnThemeChanged;
        Activated -= OnActivated;
        Deactivated -= OnDeactivated;
        Closing -= OnWindowClosing;
        manager.BoardClosed -= OnBoardClosed;
        if (!BoardOwners.ClosingAll) _ = BoardOwners.ReleaseAsync(manager, last.BoardId, updatedAt);
    }
}
