using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// One open board: its head, the board or the document view with the bottom row over it, and the chat column at the
/// right. A room (BoardRoom) holds one page at a time and puts another in its place when a board is picked from the list;
/// everything that belongs to the board, its handlers and timers goes with the page, which can go on in another room.
internal sealed partial class BoardPage : Grid, IDisposable
{
    private readonly BoardManager manager;
    private readonly BoardUiState state;

    private readonly BoardLodCache lodCache = new();
    private readonly WpfBoardSurface surface;
    private readonly BoardInlineEditor inlineEditor;
    private readonly BoardWorkCardFloat workFloat;
    private readonly BoardEmptyStart emptyStart;
    private readonly BoardUiCards uiCards;
    private readonly BoardUiDraftCards draftCards;

    private readonly BoardHeaderBar headerBar;
    private readonly SmoothBorder stagePlate;

    private readonly Grid stage = new();
    private readonly Grid boardStage = new();
    private readonly BoardToolRow toolRow;
    private readonly BoardChatColumn chatColumn;
    private readonly BoardSharePopover sharePopover;
    private readonly BoardNoticeStack notices;
    private readonly BoardToast toast = new();

    // made when first asked for: most boards are looked at without them
    private BoardDocumentView? documentView;
    private BoardImageLine? imageLine;

    // redraws when a guest's soft lock runs out
    private readonly DispatcherTimer leaseTimer = new();
    private bool disposed;

    // LetClose said no, and the board has not been written since
    private bool closeRefused;

    public BoardPage(BoardManager manager, string boardId, Func<string> viewerHtmlProvider)
    {
        ArgumentNullException.ThrowIfNull(manager);
        this.manager = manager;
        state = new BoardUiState(manager, boardId, Tr("나", "Me"));

        surface = new WpfBoardSurface(state, new BoardCardPainter { ActiveLeases = state.ActiveLeases }, new BoardMarkupPainter(), lodCache);
        inlineEditor = new BoardInlineEditor(state);
        chatColumn = new BoardChatColumn(state, lodCache);
        workFloat = new BoardWorkCardFloat(state, surface, inlineEditor);
        surface.HintObstacle = workFloat;
        emptyStart = new BoardEmptyStart(state, surface);
        uiCards = new BoardUiCards(state, surface.UiLayer, lodCache);
        draftCards = new BoardUiDraftCards(state, surface.DraftLayer, uiCards);
        headerBar = new BoardHeaderBar(state, new BoardHeaderActions(() => Shelf?.NewBoard(), () => Shelf?.ExportBoard(BoardId), () => Shelf?.ImportBoard(), () => Launch.Open(state.BoardDir), surface.FitToContent, surface.ZoomTo));
        toolRow = new BoardToolRow(state);
        sharePopover = new BoardSharePopover(state, viewerHtmlProvider);
        OutsidePress.Closes(sharePopover, () => state.SetSharePopoverOpen(false), OutsideClick.UsedUp, headerBar.ShareButton);
        notices = new BoardNoticeStack(state);
        if (manager.Store.TakePasswordNotice(boardId))
            notices.Show(new BoardNotice("passwords", G.Warning, Tr("라이브 카드 비밀번호 제외", "Live card passwords excluded"),
                Tr("저장된 비밀번호는 공유하지 않으며 다음에 보드를 저장할 때 삭제합니다.", "Saved passwords are not shared and are removed when the board is saved."), [], null));
        toast.Margin = new Thickness(BoardPanelKit.Gap, 0, BoardPanelKit.Gap, BoardToolRow.BottomReserve);

        boardStage.Children.Add(surface);
        boardStage.Children.Add(emptyStart);
        boardStage.Children.Add(inlineEditor);
        boardStage.Children.Add(workFloat);

        stage.Children.Add(boardStage);
        stage.Children.Add(toolRow);
        stage.Children.Add(toast);
        stage.Children.Add(notices);
        stagePlate = new SmoothBorder { ClipToBounds = true, Child = stage };
        stagePlate.SizeChanged += (_, _) => ClipStage();

        RowDefinitions.Add(new RowDefinition { Height = new GridLength(BoardHeaderBar.BarHeight) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var headerLine = new PartLine { VerticalAlignment = VerticalAlignment.Bottom };
        SetColumnSpan(headerBar, 2);
        SetColumnSpan(headerLine, 2);
        SetRow(stagePlate, 1);
        SetRow(chatColumn, 1);
        SetColumn(chatColumn, 1);
        SetRow(sharePopover, 1);
        SetColumnSpan(sharePopover, 2);
        Children.Add(headerBar);
        Children.Add(headerLine);
        Children.Add(stagePlate);
        Children.Add(chatColumn);
        Children.Add(sharePopover); // over the board and the column alike

        state.FocusItemRequested += OnFocusItemRequested;
        state.EditItemRequested += OnEditItemRequested;
        state.EditFrameRequested += OnEditFrameRequested;
        state.EditCommentRequested += OnEditCommentRequested;
        state.OpenInDocViewRequested += OnOpenInDocViewRequested;
        state.ViewportChanged += OnViewportChanged;
        state.UiModeChanged += SyncUiMode;
        state.SnapshotChanged += OnSnapshotChanged;
        state.SelectionChanged += OnSelectionChanged;
        state.Told += Say;
        chatColumn.WantedChanged += OnChatWanted;

        // the board's events come in on any thread and are taken over to this one
        manager.Changed += OnManagerChanged;
        manager.LeaseChanged += OnLeaseChanged;
        manager.AiBatchApplied += OnAiBatchApplied;
        manager.CursorMoved += OnCursorMoved;
        manager.AssetArrived += OnAssetArrived;
        leaseTimer.Tick += OnLeaseExpired;
        Loaded += OnFirstLoaded;

        Restyle();
        SyncUiMode();
    }

    public BoardUiState State => state;

    public string BoardId => state.BoardId;

    /// The room it is in now; null between two.
    public IBoardShelf? Shelf { get; set; }

    /// The board's AI is working on it, or a turn sent from here is about to start.
    public bool AiAtWork => chatColumn.Panel.Starting || manager.Ai.ActiveOn(BoardId) is not null;

    /// The width the chat column asks for; 0 while it is closed.
    public double ChatWanted => chatColumn.Wanted;

    /// The chat opened, closed or is dragged: the room shares its width out again.
    public event Action? RoomChanged;

    /// The board's name changed.
    public event Action? TitleChanged;

    public string Title
    {
        get
        {
            string raw = state.Doc.Meta.Title?.Trim() ?? "";
            return raw.Length > 0 ? raw : Tr("이름 없는 보드", "Untitled Board");
        }
    }

    /// The board's decoded pictures, for the outline beside it.
    public IBoardImageProvider Pictures => lodCache;

    internal WpfBoardSurface Surface => surface;

    internal BoardDocumentView DocumentView
    {
        get
        {
            if (documentView is not null) return documentView;
            documentView = new BoardDocumentView(state, lodCache) { Visibility = Visibility.Collapsed };
            stage.Children.Insert(stage.Children.IndexOf(boardStage) + 1, documentView);
            return documentView;
        }
    }

    internal BoardImageLine PictureLine
    {
        get
        {
            if (imageLine is not null) return imageLine;
            imageLine = new BoardImageLine(state, surface, inlineEditor, lodCache);
            boardStage.Children.Add(imageLine);
            return imageLine;
        }
    }

    internal BoardWorkCardFloat WorkCard => workFloat;

    internal BoardEmptyStart EmptyStart => emptyStart;

    internal BoardChatColumn Chat => chatColumn;

    internal BoardToolRow Tools => toolRow;

    internal BoardHeaderBar Head => headerBar;

    internal BoardUiCards UiCards => uiCards;

    /// The chat column's width as the room shares it out, 0 while it is closed.
    public void SetChatWidth(double width)
    {
        if (width > 0 && chatColumn.Width != width) chatColumn.Width = width;
    }

    /// What is not the board's own takes this much of the head's left and right end.
    public void SetHeadRoom(double lead, double tail) => headerBar.SetRoom(lead, tail);

    /// The menus and cards that lie open over the board, put away as it goes out of sight.
    public void CloseCards()
    {
        headerBar.CloseMenus();
        toolRow.CloseDrawer();
        state.SetSharePopoverOpen(false);
    }

    /// The page's left edge is about to move `dx` across the window: the board stays where it is on the screen.
    public void LeftEdgeMoves(double dx) => surface.LeftEdgeMoves(dx);

    public void Say(string message) => toast.Show(message);

    /// The board's name in the head ready to be typed over.
    public void BeginRename() => headerBar.BeginTitleEdit();

    /// A new Markdown card, open in the document view for writing.
    public void NewMarkdownCard()
    {
        state.SetViewMode(BoardViewMode.Document);
        DocumentView.CreateNewMarkdownCard();
    }

    public void Restyle()
    {
        if (disposed) return;
        stagePlate.Background = BoardPanelKit.Frozen(BoardCanvasColors.FromTheme().Ground);
        double air = BoardWindowLayout.Air;
        stagePlate.Margin = new Thickness(air, 0, air, air);
        chatColumn.Margin = new Thickness(0, 0, air, air);
        ClipStage();
        headerBar.Restyle();
        toolRow.Restyle();
        documentView?.Restyle();
        sharePopover.Restyle();
        notices.Restyle();
        surface.Restyle();
        uiCards.Restyle();
        inlineEditor.Restyle();
        workFloat.Restyle();
        imageLine?.Restyle();
        emptyStart.Restyle();
        chatColumn.Restyle();
    }

    /// On a plate of its own the board ends at the plate's round corners. Made again for another size or style only, not
    /// as the board moves.
    private void ClipStage() => stagePlate.Clip = BoardWindowLayout.Air > 0 && stagePlate.ActualWidth > 0 && stagePlate.ActualHeight > 0
        ? SmoothBorder.Shape(new Rect(stagePlate.RenderSize), Radii.Card) : null;

    /// Writes whatever is still being typed: a card or comment on the board, a live card's box, the board's name, the
    /// document view. False when an edit is on the board but could not be written to its files: a session closed now
    /// loses it.
    public bool CommitPendingEdits()
    {
        Commit(inlineEditor.CommitAndClose);
        Commit(workFloat.View.Flush);
        Commit(uiCards.Flush);
        Commit(chatColumn.Panel.FlushSurfaces);
        Commit(headerBar.CommitPendingEdit);
        Commit(() => documentView?.CommitPending());
        if (!state.Session.Unsaved) return true;
        try
        {
            state.Session.SaveSnapshot(); // the log refused it: the whole board is tried once more
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            Log.Error("board save before leaving", ex);
            state.RefreshSnapshot(); // a refused edit is on the board all the same: it shows
            return false;
        }
    }

    /// Whether the window may close over this board. Not the first time its last edit cannot be written, which is said on
    /// the board: the next close leaves the edit behind.
    public bool LetClose()
    {
        if (CommitPendingEdits() || closeRefused) return true;
        closeRefused = true;
        Say(Tr("저장하지 못했습니다. 한 번 더 닫으면 저장 없이 닫힙니다.", "Could not save. Close again to close without saving."));
        return false;
    }

    /// One part's edit written; one that fails doesn't keep the others from theirs.
    private static void Commit(Action edit)
    {
        try
        {
            edit();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException or KeyNotFoundException)
        {
            Log.Error("board commit on close", ex);
        }
    }

    /// Leaves the board: what was typed is written (CommitPendingEdits) and the board saved first by the caller's call
    /// here, the session itself stays open for whoever still needs it.
    public void Dispose()
    {
        if (disposed) return;
        CommitPendingEdits(); // first: the controls that hold the text are disposed below
        disposed = true;

        leaseTimer.Stop();
        leaseTimer.Tick -= OnLeaseExpired;
        Loaded -= OnFirstLoaded;
        chatColumn.WantedChanged -= OnChatWanted;

        state.FocusItemRequested -= OnFocusItemRequested;
        state.EditItemRequested -= OnEditItemRequested;
        state.EditFrameRequested -= OnEditFrameRequested;
        state.EditCommentRequested -= OnEditCommentRequested;
        state.OpenInDocViewRequested -= OnOpenInDocViewRequested;
        state.ViewportChanged -= OnViewportChanged;
        state.UiModeChanged -= SyncUiMode;
        state.SnapshotChanged -= OnSnapshotChanged;
        state.SelectionChanged -= OnSelectionChanged;
        state.Told -= Say;

        manager.Changed -= OnManagerChanged;
        manager.LeaseChanged -= OnLeaseChanged;
        manager.AiBatchApplied -= OnAiBatchApplied;
        manager.CursorMoved -= OnCursorMoved;
        manager.AssetArrived -= OnAssetArrived;

        headerBar.Dispose();
        toolRow.Dispose();
        toast.Dispose();
        sharePopover.Dispose();
        notices.Dispose();
        documentView?.Dispose();
        workFloat.Dispose();
        imageLine?.Dispose();
        emptyStart.Dispose();
        chatColumn.Dispose();
        draftCards.Dispose(); // before the live cards, which may hold a draft's view
        uiCards.Dispose(); // before the surface, which clears the layer the views are in
        long pictureBytes = lodCache.UsedBytes;
        surface.Dispose();
        lodCache.Dispose();
        MemoryTrim.AfterBigWork("board", pictureBytes);

        try
        {
            if (!state.Session.IsClosed) state.Session.SaveSnapshot();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException)
        {
            Log.Error("board save on close", ex);
        }
    }
}
