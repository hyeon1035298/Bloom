using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Threading;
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

/// The window of Bloom Board: the left side (the board list and the outline) beside one open board (BoardPage). A board
/// picked from the list takes the last one's place in the same window; a board is open in one window at most. How the
/// width is shared out is in BoardWindow.Room.cs, what the list can do in BoardWindow.Shelf.cs.
internal sealed partial class BoardWindow : Window, IStyled
{
    private static readonly object WindowsGate = new();

    /// Every open window by the board it shows.
    private static readonly Dictionary<string, BoardWindow> OpenWindows = new(StringComparer.Ordinal);

    /// QA: new board windows open off-screen and unactivated (no foreground steal during automated captures).
    internal static bool OffScreenForQa;

    // CloseAll is closing the windows: nothing is asked, and the caller stops the boards itself
    private static bool closingAll;

    private readonly BoardManager manager;
    private readonly Func<string> viewerHtmlProvider;
    private readonly WindowCaption chrome;
    private readonly Grid root = new();
    private readonly BoardSide side;
    private BoardPage page;

    private bool closed;
    private bool askingToClose;
    private bool closeConfirmed;

    private BoardWindow(BoardManager manager, string boardId, Func<string>? viewerHtmlProvider)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentException.ThrowIfNullOrEmpty(boardId);
        this.manager = manager;
        // a share serves the real web viewer unless the caller (a test) brings a page of its own
        this.viewerHtmlProvider = viewerHtmlProvider ?? BoardWebViewerAssets.GetHtml;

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
        chrome = new WindowCaption(this, root, () => BoardHeaderBar.BarHeight);
        page = NewPage(boardId);
        side = new BoardSide(manager, this);
        foldTab = new BoardFoldTab(UnfoldSide);
        BuildRoom();

        Content = root;
        Theme.Scaled(this, root);
        Share(Width / Theme.Scale); // the shares are right before the first layout: nothing moves after it shows

        manager.BoardClosed += OnBoardClosed;
        BoardApprovals.Register(manager);
        PreviewKeyDown += OnPreviewKeyDown;
        Theme.Changed += OnThemeChanged;
        Activated += OnActivated;
        Deactivated += OnDeactivated;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        SyncTitle();
        Restyle();
        side.Follow(page);
    }

    internal BoardUiState StateForQa => page.State;

    internal WpfBoardSurface SurfaceForQa => page.Surface;

    internal BoardDocumentView DocumentViewForQa => page.DocumentView;

    internal BoardWorkCardFloat WorkCardForQa => page.WorkCard;

    internal BoardImageLine PictureLineForQa => page.PictureLine;

    internal BoardEmptyStart EmptyStartForQa => page.EmptyStart;

    internal BoardChatColumn ChatForQa => page.Chat;

    internal BoardToolRow ToolsForQa => page.Tools;

    internal FrameworkElement ShareButtonForQa => page.Head.ShareButton;

    internal BoardUiCards UiCardsForQa => page.UiCards;

    internal BoardSide SideForQa => side;

    internal IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// Shows a board: in the window that has it already, else in a new one (launcher, commands, deep links).
    internal static BoardWindow Open(BoardManager manager, string boardId, Func<string>? viewerHtmlProvider = null)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentException.ThrowIfNullOrEmpty(boardId);
        if (WindowOf(boardId) is { } existing)
        {
            BringForward(existing);
            return existing;
        }

        var window = new BoardWindow(manager, boardId, viewerHtmlProvider);
        lock (WindowsGate) OpenWindows[boardId] = window;
        window.Show();
        BringForward(window);
        return window;
    }

    private static void BringForward(BoardWindow window)
    {
        if (window.WindowState == WindowState.Minimized) Win32.ShowWindow(window.Handle, Win32.SW_RESTORE);
        if (OffScreenForQa) return;
        Unattended.Activate(window);
        Win32.ForceForeground(window.Handle);
    }

    private static BoardWindow? WindowOf(string boardId)
    {
        lock (WindowsGate) return OpenWindows.TryGetValue(boardId, out var window) && !window.closed ? window : null;
    }

    /// Exports a frame PNG through an already-open BoardWindow's WpfBoardSurface (returns null when board is not open).
    internal static Task<string>? TryExportFrameAsync(BoardFrameExport request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        return WindowOf(request.BoardId)?.page.Surface.ExportFrameAsync(request, ct); // goes to the window's thread itself, `ct` with it
    }

    /// How many board windows are open (QA: none left once a test closed its own).
    internal static int OpenCount
    {
        get
        {
            lock (WindowsGate) return OpenWindows.Values.Count(w => !w.closed);
        }
    }

    /// The board of the window in front: the active one, else any open one; null when no board window is open. UI thread.
    internal static string? FrontBoardId
    {
        get
        {
            lock (WindowsGate)
            {
                var open = OpenWindows.Values.Where(w => !w.closed).ToList();
                return (open.Find(w => w.IsActive) ?? open.FirstOrDefault())?.ShownId;
            }
        }
    }

    /// The window a question belongs to: the board's, else any board's; none for QA's off-screen windows.
    internal static Window? OwnerFor(string boardId)
    {
        if (OffScreenForQa) return null;
        lock (WindowsGate)
        {
            if (OpenWindows.TryGetValue(boardId, out var win) && !win.closed && win.IsVisible) return win;
            return OpenWindows.Values.FirstOrDefault(w => !w.closed && w.IsVisible);
        }
    }

    /// Brings a card into view and selects it (a picture Bloom Lens just sent).
    internal void FocusItem(string itemId) => page.State.RequestFocusItem(itemId);

    /// Closes every board window (a quit, 설정 › 데이터's 보드 지우기); each saves its board as its own close does. A
    /// shared one is not asked about, and the shares and sessions are left to the caller, which stops them all and waits
    /// (BoardManager.DisposeAsync). UI thread.
    internal static void CloseAll()
    {
        List<BoardWindow> open;
        lock (WindowsGate) open = [.. OpenWindows.Values];
        bool before = closingAll;
        closingAll = true;
        try
        {
            foreach (var window in open)
                if (!window.closed) window.Close();
        }
        finally
        {
            closingAll = before;
        }
    }

    public void Restyle()
    {
        if (closed) return;
        chrome.Apply();
        side.Restyle();
        foldTab.Restyle();
        page.Restyle();
        Share();
    }

    private BoardPage NewPage(string boardId) => new(manager, boardId, viewerHtmlProvider, NewBoard, () => ExportBoard(ShownId), ImportBoard);

    private void OnThemeChanged()
    {
        if (!closed) Restyle();
    }

    private void SyncTitle()
    {
        if (!closed) Title = page.Title + " - Bloom";
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (side.HandleKey(e.Key) || (e.Key == Key.Escape && ClosePeek()))
        {
            e.Handled = true;
            return;
        }
        // the list's own boxes (a name, 보드 찾기) take every key typed in them, and F2 there names the row it is on
        if (side.IsKeyboardFocusWithin && (Keyboard.FocusedElement is TextBox || e.Key == Key.F2)) return;
        page.OnKey(e);
    }

    private void OnActivated(object? sender, EventArgs e) => side.Refresh();

    /// The window steps back: the board's small picture is brought up to date meanwhile.
    private void OnDeactivated(object? sender, EventArgs e)
    {
        if (!closed) BoardCovers.Renew(manager, ShownId, page.State.Doc.Meta.UpdatedAt);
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
        if (closingAll || !manager.IsOpen(ShownId)) return; // nothing left to write to, or to stop sharing
        if (!page.LetClose())
        {
            e.Cancel = true;
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (!closed) BringForward(this);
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

    /// A board goes with the window or page that showed it, so no share or AI run is left going with nothing to show it.
    /// The UI thread is not held while the share comes down; a window opened for the board meanwhile keeps it open.
    /// `updatedAt`: the board's last change as its page knew it, for its small picture.
    private static async Task ReleaseBoardAsync(BoardManager manager, string boardId, long updatedAt)
    {
        try
        {
            manager.Ai.StopBoard(boardId);
            await manager.StopShareAsync(boardId);
            await manager.ArrivalsAsync(boardId); // files still being copied in are placed before the board closes
            if (WindowOf(boardId) is null) await manager.CloseAsync(boardId);
            BoardCovers.Renew(manager, boardId, Math.Max(updatedAt, manager.Store.Find(boardId)?.UpdatedAt ?? 0));
        }
        catch (Exception e)
        {
            Log.Error("board close", e);
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (closed) return;
        string boardId = ShownId;
        long updatedAt = page.State.Doc.Meta.UpdatedAt;
        LeavePage(page);
        closed = true;

        bool last;
        lock (WindowsGate)
        {
            if (OpenWindows.TryGetValue(boardId, out var current) && ReferenceEquals(current, this)) OpenWindows.Remove(boardId);
            last = !OpenWindows.Values.Any(w => ReferenceEquals(w.manager, manager));
        }

        side.Close();
        Theme.Changed -= OnThemeChanged;
        Activated -= OnActivated;
        Deactivated -= OnDeactivated;
        Closing -= OnWindowClosing;
        manager.BoardClosed -= OnBoardClosed;
        if (last) BoardApprovals.Unregister(manager);
        if (!closingAll) _ = ReleaseBoardAsync(manager, boardId, updatedAt);
    }
}
