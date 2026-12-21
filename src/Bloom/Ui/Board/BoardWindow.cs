using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Mcp;
using Bloom.Board.WebViewer;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;
using Microsoft.Win32;

namespace Bloom.Ui.Board;

/// Standalone WPF window for one Bloom Board: DewWindowChrome (Dew glass + rounded 12px board plate inset 6px in Dew,
/// full-bleed board + 1px hairlines in Default), 40px minimal header, Board/Document views, the work card floating
/// beside the selection and the chat window over the right edge, floating tool pill, outline & share popovers, AI Undo
/// toast, and MCP destructive/local-asset approval dialogs.
internal sealed class BoardWindow : Window, IStyled
{
    private const double DewPlateInset = 6;
    private const double DewPlateRadius = 12;
    private const string PeerCursorColor = "#1F6FB0";

    private static readonly object WindowsGate = new();
    private static readonly Dictionary<string, BoardWindow> OpenWindows = new(StringComparer.Ordinal);
    private static readonly HashSet<BoardManager> PolicyRegistered = [];
    private static readonly Func<BoardDeleteAsk, CancellationToken, Task<bool>> DestructiveApprover = ApproveDestructiveAsync;
    private static readonly Func<string, IReadOnlyList<string>, CancellationToken, Task<bool>> LocalAssetsApprover = ApproveLocalAssetsAsync;

    /// QA: new board windows open off-screen and unactivated (no foreground steal during automated captures).
    internal static bool OffScreenForQa;

    // CloseAll is closing the windows: nothing is asked, and the caller stops the boards itself
    private static bool closingAll;

    private readonly BoardManager manager;
    private readonly Func<string> viewerHtmlProvider;
    private readonly BoardUiState state;
    private readonly DewWindowChrome chrome;
    private readonly Grid root = new();
    private readonly SmoothBorder headerLine;
    private readonly Grid mainGrid = new();
    private readonly SmoothBorder stagePlate;
    private readonly Grid boardStage = new();
    private readonly Grid stageGrid = new();

    private readonly BoardLodCache lodCache;
    private readonly BoardCardPainter cardPainter;
    private readonly BoardMarkupPainter markupPainter;
    private readonly WpfBoardSurface surface;
    private readonly BoardInlineEditor inlineEditor;
    private readonly BoardChatBubble chatBubble;
    private readonly BoardWorkCardFloat workFloat;
    private readonly BoardUiCards uiCards;
    private readonly BoardUiDraftCards draftCards;

    private readonly BoardHeaderBar headerBar;
    private readonly BoardToolPill toolPill;
    private readonly BoardOutlinePopover outlinePopover;
    private readonly BoardDocumentView documentView;
    private readonly BoardSharePopover sharePopover;
    private readonly BoardNoticeStack notices;

    // Floating top-center AI Undo Toast
    private readonly SmoothBorder aiToast;
    private readonly TextBlock aiToastText;
    private readonly SmoothBorder aiUndoButton;
    private readonly DispatcherTimer aiToastTimer = new() { Interval = TimeSpan.FromSeconds(10) };
    private string? activeAiBatchId;
    // redraws when a guest's soft lock runs out
    private readonly DispatcherTimer leaseTimer = new();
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

        state = new BoardUiState(manager, boardId, Tr("나", "Me"));

        Title = FormatWindowTitle();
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

        // Detached stub lets DewWindowChrome manage window glass/shape/lights/buttons without painting a split-sidebar plate.
        var chromePageStub = new Grid();
        chrome = new DewWindowChrome(this, root, () => BoardHeaderBar.BarHeight) { Page = chromePageStub };

        lodCache = new BoardLodCache();
        cardPainter = new BoardCardPainter { ActiveLeases = state.ActiveLeases };
        markupPainter = new BoardMarkupPainter();
        surface = new WpfBoardSurface(state, cardPainter, markupPainter, lodCache);
        inlineEditor = new BoardInlineEditor(state);
        chatBubble = new BoardChatBubble(state, lodCache);
        workFloat = new BoardWorkCardFloat(state, surface, inlineEditor, () => chatBubble.Room);
        uiCards = new BoardUiCards(state, surface.UiLayer, lodCache);
        draftCards = new BoardUiDraftCards(state, surface.DraftLayer, uiCards);

        headerBar = new BoardHeaderBar(
            state,
            chrome,
            onNewBoard: CreateAndOpenNewBoard,
            onSwitchBoard: id => Open(manager, id, viewerHtmlProvider),
            onExportPackage: ExportPackage,
            onImportPackage: ImportPackage,
            onOpenFolder: () => Launch.Open(state.BoardDir));

        toolPill = new BoardToolPill(
            state,
            onFitView: () => surface.FitToContent(),
            getViewportSize: () => new Size(
                boardStage.ActualWidth > 1 ? boardStage.ActualWidth : Math.Max(400, Width),
                boardStage.ActualHeight > 1 ? boardStage.ActualHeight : Math.Max(300, Height - BoardHeaderBar.BarHeight)));

        outlinePopover = new BoardOutlinePopover(state);
        documentView = new BoardDocumentView(state);
        sharePopover = new BoardSharePopover(state, viewerHtmlProvider);
        notices = new BoardNoticeStack(state);

        // AI Undo Toast
        aiToastText = Theme.T("", 12.5, Theme.P.Text, Theme.Medium, false);
        var undoLabel = Theme.Label(Tr("되돌리기", "Undo"), 12, Theme.P.Text, Theme.Semi, inBorder: true);
        var undoGlyph = Theme.Glyph(G.Undo, 11, Theme.P.Text);
        undoGlyph.Margin = new Thickness(0, 0, 5, 0);
        var undoRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        undoRow.Children.Add(undoGlyph);
        undoRow.Children.Add(undoLabel);
        aiUndoButton = ButtonLook.Apply(new SmoothBorder
        {
            Role = () => Radii.Control(7, 26),
            Height = 26,
            Padding = new Thickness(9, 0, 10, 0),
            Margin = new Thickness(10, 0, 0, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            Child = undoRow,
        });
        aiUndoButton.MouseLeftButtonUp += (_, e) =>
        {
            UndoActiveAiBatch();
            e.Handled = true;
        };

        var toastRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        FrameworkElement sparkle = Theme.Sparkle(13, Theme.P.Accent);
        sparkle.Margin = new Thickness(0, 0, 8, 0);
        toastRow.Children.Add(sparkle);
        toastRow.Children.Add(aiToastText);
        toastRow.Children.Add(aiUndoButton);

        aiToast = new SmoothBorder
        {
            Role = () => Radii.Control(12, 36),
            Height = 36,
            Padding = new Thickness(12, 0, 6, 0),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 12, 0, 0),
            Visibility = Visibility.Collapsed,
            Child = toastRow,
        };
        aiToastTimer.Tick += (_, _) =>
        {
            aiToastTimer.Stop();
            aiToast.Visibility = Visibility.Collapsed;
        };
        // the notices start below the AI toast while it shows
        aiToast.IsVisibleChanged += (_, _) => notices.Margin = new Thickness(0, aiToast.IsVisible ? 12 + aiToast.Height + 8 : 12, 0, 0);

        // Board stage: surface + inline editor + floating tool pill + the work card beside the selection + AI undo toast
        boardStage.Children.Add(surface);
        boardStage.Children.Add(inlineEditor);
        boardStage.Children.Add(toolPill);
        boardStage.Children.Add(workFloat);
        boardStage.Children.Add(aiToast);

        documentView.Visibility = Visibility.Collapsed;

        // the chat window floats over the board and the document view alike; the popovers open over it
        stageGrid.Children.Add(boardStage);
        stageGrid.Children.Add(documentView);
        stageGrid.Children.Add(chatBubble);
        stageGrid.Children.Add(notices); // over the chat window it may open, under the popovers
        stageGrid.Children.Add(outlinePopover);
        stageGrid.Children.Add(sharePopover);
        stageGrid.SizeChanged += OnStageSized;
        chatBubble.SizeChanged += OnChatSized;
        chatBubble.IsVisibleChanged += OnChatShown;

        stagePlate = new SmoothBorder
        {
            ClipToBounds = true,
            Child = stageGrid,
        };
        mainGrid.Children.Add(stagePlate);

        // Root vertical layout: 40px header + 1px hairline + main area
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(BoardHeaderBar.BarHeight) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.Children.Add(headerBar);

        headerLine = new SmoothBorder { Height = 1, Background = Theme.P.Line };
        Grid.SetRow(headerLine, 1);
        root.Children.Add(headerLine);

        Grid.SetRow(mainGrid, 2);
        root.Children.Add(mainGrid);

        Content = root;
        Theme.Scaled(this, root);
        Width = Math.Min(Width, SystemParameters.WorkArea.Width);
        Height = Math.Min(Height, SystemParameters.WorkArea.Height);

        // Wire state events
        state.FocusItemRequested += OnFocusItemRequested;
        state.EditItemRequested += OnEditItemRequested;
        state.EditCommentRequested += OnEditCommentRequested;
        state.OpenInDocViewRequested += OnOpenInDocViewRequested;
        state.ViewportChanged += OnViewportChanged;
        state.UiModeChanged += SyncUiMode;
        state.SnapshotChanged += SyncWindowTitle;

        // Wire manager events (all marshaled to UI Dispatcher)
        manager.Changed += OnManagerChanged;
        manager.BoardClosed += OnBoardClosed;
        manager.LeaseChanged += OnLeaseChanged;
        manager.AiBatchApplied += OnAiBatchApplied;
        manager.CursorMoved += OnCursorMoved;
        manager.AssetArrived += OnAssetArrived;
        RegisterPolicyApprovers(manager);

        leaseTimer.Tick += OnLeaseExpired;
        PreviewKeyDown += OnPreviewKeyDown;
        Theme.Changed += OnThemeChanged;
        Loaded += OnFirstLoaded;
        Closing += OnWindowClosing;
        Closed += OnWindowClosed;

        Restyle();
        SyncUiMode();
        chrome.Apply();
    }

    internal BoardUiState StateForQa => state;

    internal WpfBoardSurface SurfaceForQa => surface;

    internal BoardDocumentView DocumentViewForQa => documentView;

    internal BoardWorkCardFloat WorkCardForQa => workFloat;

    internal BoardChatBubble ChatForQa => chatBubble;

    internal BoardUiCards UiCardsForQa => uiCards;

    internal IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// Single-window-per-board entry point used by W2-D (launcher, commands, deep links).
    internal static BoardWindow Open(BoardManager manager, string boardId, Func<string>? viewerHtmlProvider = null)
    {
        ArgumentNullException.ThrowIfNull(manager);
        ArgumentException.ThrowIfNullOrEmpty(boardId);

        BoardWindow? existing;
        lock (WindowsGate) OpenWindows.TryGetValue(boardId, out existing);
        if (existing is not null && !existing.closed)
        {
            if (existing.WindowState == WindowState.Minimized)
                Win32.ShowWindow(existing.Handle, Win32.SW_RESTORE);
            if (!OffScreenForQa)
            {
                Unattended.Activate(existing);
                Win32.ForceForeground(existing.Handle);
            }
            return existing;
        }

        var window = new BoardWindow(manager, boardId, viewerHtmlProvider);
        lock (WindowsGate) OpenWindows[boardId] = window;
        window.Show();
        if (!OffScreenForQa)
        {
            Unattended.Activate(window);
            Win32.ForceForeground(window.Handle);
        }
        return window;
    }

    /// Exports a frame PNG through an already-open BoardWindow's WpfBoardSurface (returns null when board is not open).
    internal static Task<string>? TryExportFrameAsync(BoardFrameExport request, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(request);
        BoardWindow? window;
        lock (WindowsGate) OpenWindows.TryGetValue(request.BoardId, out window);
        if (window is null || window.closed) return null;
        return window.surface.ExportFrameAsync(request, ct); // goes to the window's thread itself, `ct` with it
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
                return (open.Find(w => w.IsActive) ?? open.FirstOrDefault())?.state.BoardId;
            }
        }
    }

    /// Brings a card into view and selects it (a picture Bloom Lens just sent).
    internal void FocusItem(string itemId) => state.RequestFocusItem(itemId);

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

        BoardCanvasColors colors = BoardCanvasColors.FromTheme();
        var plateBg = new SolidColorBrush(colors.Ground);
        plateBg.Freeze();
        stagePlate.Background = plateBg;

        if (UiStyle.Dew)
        {
            headerLine.Visibility = Visibility.Collapsed;
            stagePlate.CornerRadius = new CornerRadius(DewPlateRadius);
            stagePlate.Margin = new Thickness(DewPlateInset, 0, DewPlateInset, DewPlateInset);
            stagePlate.BorderBrush = Theme.P.CardLine;
            stagePlate.BorderThickness = new Thickness(1);
        }
        else
        {
            headerLine.Visibility = Visibility.Visible;
            stagePlate.CornerRadius = new CornerRadius(0);
            stagePlate.Margin = new Thickness(0);
            stagePlate.BorderBrush = null;
            stagePlate.BorderThickness = new Thickness(0);
        }

        MenuCard.Paint(aiToast);
        if (UiStyle.Dew) aiToast.LiftDew(DewLook.For(Theme.P.Dark).Capsule);
        else aiToast.Lift(14, 4, Theme.P.Dark ? 0.35 : 0.14);

        headerBar.Restyle();
        toolPill.Restyle();
        outlinePopover.Restyle();
        documentView.Restyle();
        sharePopover.Restyle();
        notices.Restyle();
        surface.Restyle();
        uiCards.Restyle();
        inlineEditor.Restyle();
        workFloat.Restyle();
        chatBubble.Restyle();
    }

    private void OnStageSized(object sender, SizeChangedEventArgs e)
    {
        if (!closed && e.WidthChanged) chatBubble.Fit(stageGrid.ActualWidth);
    }

    // the work card keeps clear of the chat window as it opens, closes or is dragged wider
    private void OnChatSized(object sender, SizeChangedEventArgs e)
    {
        if (!closed && e.WidthChanged) workFloat.Place();
    }

    private void OnChatShown(object sender, DependencyPropertyChangedEventArgs e)
    {
        if (!closed) workFloat.Place();
    }

    private void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        if (!closed && state.ViewMode == BoardViewMode.Board) surface.FitToContent();
    }

    private void OnThemeChanged()
    {
        if (closed) return;
        Restyle();
    }

    private void SyncUiMode()
    {
        if (closed) return;
        bool isDoc = state.ViewMode == BoardViewMode.Document;
        if (isDoc && inlineEditor.IsEditing) inlineEditor.CommitAndClose();
        if (!isDoc && documentView.Visibility == Visibility.Visible) documentView.CommitPending();

        boardStage.Visibility = isDoc ? Visibility.Collapsed : Visibility.Visible;
        documentView.Visibility = isDoc ? Visibility.Visible : Visibility.Collapsed;
    }

    private void SyncWindowTitle()
    {
        if (!closed) Title = FormatWindowTitle();
    }

    private string FormatWindowTitle()
    {
        string raw = state.Doc.Meta.Title?.Trim() ?? "";
        return (raw.Length > 0 ? raw : Tr("이름 없는 보드", "Untitled Board")) + " - Bloom";
    }

    private void OnFocusItemRequested(string itemId)
    {
        if (closed) return;
        if (state.ViewMode != BoardViewMode.Board) state.SetViewMode(BoardViewMode.Board);
        // placed from outside a moment ago: the refresh OnManagerChanged queued hasn't run yet
        if (state.FindLiveItem(itemId) is null) state.RefreshSnapshot();
        surface.FocusItem(itemId);
    }

    private void OnEditItemRequested(string itemId)
    {
        if (closed) return;
        if (state.FindLiveItem(itemId) is { } item) inlineEditor.BeginEditItem(item);
    }

    private void OnEditCommentRequested(string commentId)
    {
        if (closed) return;
        BoardPinComment? comment = state.Doc.Comments.FirstOrDefault(c => string.Equals(c.Id, commentId, StringComparison.Ordinal));
        if (comment is not null) inlineEditor.BeginEditComment(comment);
    }

    private void OnOpenInDocViewRequested(string itemId)
    {
        if (!closed) documentView.FocusMarkdownItem(itemId);
    }

    private void OnViewportChanged()
    {
        if (!closed && inlineEditor.IsEditing) inlineEditor.SyncPosition();
    }

    private void OnManagerChanged(BoardChanged changed)
    {
        // a local change made outside the window (a picture or lab results sent to this open board) is shown too
        if (closed || changed.BoardId != state.BoardId || (changed.Source == BoardChangeSource.Local && state.ApplyingOwnOps)) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!closed) state.RefreshSnapshot();
        });
    }

    private void OnBoardClosed(string closedBoardId)
    {
        if (closed || closedBoardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!closed) Close();
        });
    }

    private void OnLeaseChanged(BoardLeaseChanged lease)
    {
        if (closed || lease.BoardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (closed) return;
            state.UpdateLease(lease.ItemId, lease.Lease);
            ScheduleLeaseExpiry();
        });
    }

    private void ScheduleLeaseExpiry()
    {
        leaseTimer.Stop();
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        long next = state.ActiveLeases.Values.Where(l => l.IsHeld(now)).Select(l => l.LeaseUntilUtcMs).DefaultIfEmpty(0).Min();
        if (next == 0) return;
        leaseTimer.Interval = TimeSpan.FromMilliseconds(Math.Min(next - now + 100, 60_000));
        leaseTimer.Start();
    }

    private void OnLeaseExpired(object? sender, EventArgs e)
    {
        if (closed) return;
        surface.Invalidate();
        documentView.RefreshLease();
        ScheduleLeaseExpiry();
    }

    private void OnCursorMoved(BoardCursorMoved moved)
    {
        if (closed || moved.BoardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (closed) return;
            long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            state.UpdateRemoteCursor(new BoardRemoteCursor(moved.PeerId, moved.Nick, PeerCursorColor, moved.X, moved.Y, now));
            if (moved.Laser is { } press) state.AddRemoteLaserDot(new BoardLaserDot(moved.X, moved.Y, now, press, moved.PeerId));
        });
    }

    /// A guest's picture finished arriving: the cards that were waiting for it are drawn again.
    private void OnAssetArrived(string boardId)
    {
        if (closed || boardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!closed) surface.Invalidate();
        });
    }

    private void OnAiBatchApplied(BoardUndoNotice notice)
    {
        if (closed || notice.BoardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (closed) return;
            state.RefreshSnapshot();
            ShowAiUndoToast(notice);
        });
    }

    private void ShowAiUndoToast(BoardUndoNotice notice)
    {
        activeAiBatchId = notice.BatchId;
        aiToastText.Text = string.IsNullOrWhiteSpace(notice.Summary)
            ? Tr($"AI가 항목 {notice.AffectedCount}개를 추가했습니다.", $"AI added {notice.AffectedCount} items.")
            : notice.Summary;
        aiUndoButton.Visibility = manager.CanUndoAiBatch(state.BoardId, notice.BatchId)
            ? Visibility.Visible
            : Visibility.Collapsed;
        aiToast.Visibility = Visibility.Visible;
        aiToastTimer.Stop();
        aiToastTimer.Start();
    }

    private void ShowSimpleToast(string message)
    {
        activeAiBatchId = null;
        aiToastText.Text = message;
        aiUndoButton.Visibility = Visibility.Collapsed;
        aiToast.Visibility = Visibility.Visible;
        aiToastTimer.Stop();
        aiToastTimer.Start();
    }

    private void UndoActiveAiBatch()
    {
        if (string.IsNullOrEmpty(activeAiBatchId)) return;
        string batchId = activeAiBatchId;
        activeAiBatchId = null;
        aiToastTimer.Stop();
        aiToast.Visibility = Visibility.Collapsed;
        manager.UndoAiBatch(state.BoardId, batchId);
        state.RefreshSnapshot();
    }

    private void OnPreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (headerBar.HandleKey(e.Key) || toolPill.HandleKey(e.Key) || surface.HandleMenuKey(e.Key))
        {
            e.Handled = true;
            return;
        }

        if (e.Key == Key.Escape)
        {
            if (state.OutlineOpen)
            {
                state.SetOutlineOpen(false);
                e.Handled = true;
                return;
            }
            if (state.SharePopoverOpen)
            {
                state.SetSharePopoverOpen(false);
                e.Handled = true;
                return;
            }
            if (inlineEditor.IsEditing)
            {
                inlineEditor.Cancel();
                e.Handled = true;
                return;
            }
            if (state.Tool != BoardTool.Select)
            {
                state.SetTool(BoardTool.Select);
                e.Handled = true;
                return;
            }
        }

        // Do not hijack typing shortcuts when focus is inside a text input or a live card's controls
        if (Keyboard.FocusedElement is TextBoxBase || surface.IsFromLiveCard(e.OriginalSource)) return;

        ModifierKeys mods = Keyboard.Modifiers;
        if (mods == ModifierKeys.Control)
        {
            switch (e.Key)
            {
                case Key.Z:
                    state.Undo();
                    e.Handled = true;
                    return;
                case Key.Y:
                    state.Redo();
                    e.Handled = true;
                    return;
                case Key.D0:
                case Key.NumPad0:
                    state.Viewport.ZoomAt(new Point(boardStage.ActualWidth * 0.5, boardStage.ActualHeight * 0.5), 1.0);
                    state.NotifyViewportChanged();
                    e.Handled = true;
                    return;
                case Key.D1:
                case Key.NumPad1:
                    surface.FitToContent();
                    e.Handled = true;
                    return;
            }
        }
        else if (mods == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.Z)
        {
            state.Redo();
            e.Handled = true;
            return;
        }
        else if (mods == ModifierKeys.None && state.ViewMode == BoardViewMode.Board)
        {
            switch (e.Key)
            {
                case Key.V:
                    state.SetTool(BoardTool.Select);
                    e.Handled = true;
                    return;
                case Key.H:
                    state.SetTool(BoardTool.Hand);
                    e.Handled = true;
                    return;
                case Key.P:
                    state.SetTool(BoardTool.Pen);
                    e.Handled = true;
                    return;
                case Key.M:
                    state.SetTool(BoardTool.Highlighter);
                    e.Handled = true;
                    return;
                case Key.E:
                    state.SetTool(BoardTool.Eraser);
                    e.Handled = true;
                    return;
                case Key.L:
                    state.SetTool(BoardTool.Laser);
                    e.Handled = true;
                    return;
                case Key.S:
                    state.SetTool(BoardTool.Sticky);
                    e.Handled = true;
                    return;
                case Key.C:
                    state.SetTool(BoardTool.PinComment);
                    e.Handled = true;
                    return;
            }
        }
    }

    private void CreateAndOpenNewBoard()
    {
        try
        {
            BoardSession created = manager.Create(Tr("새 보드", "New Board"));
            Open(manager, created.Id, viewerHtmlProvider);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("board create", e);
        }
    }

    private void ExportPackage()
    {
        string safeName = SanitizeFileName(state.Doc.Meta.Title);
        var dialog = new SaveFileDialog
        {
            Title = Tr(".bloomboard 내보내기", "Export .bloomboard"),
            Filter = Tr("Bloom 보드 패키지|*.bloomboard", "Bloom board package|*.bloomboard"),
            DefaultExt = BoardPackage.FileExtension,
            FileName = safeName + BoardPackage.FileExtension,
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            state.Session.SaveSnapshot();
            manager.Store.ExportPackage(state.BoardId, dialog.FileName);
            ShowSimpleToast(Tr(".bloomboard 패키지를 내보냈습니다.", "Exported .bloomboard package."));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Error("board export package", e);
            ConfirmWindow.Tell(this, Tr("내보내기 실패", "Export failed"), Tr("보드 패키지를 내보내지 못했습니다.", "Could not export the board package."));
        }
    }

    private void ImportPackage()
    {
        var dialog = new OpenFileDialog
        {
            Title = Tr(".bloomboard 불러오기", "Import .bloomboard"),
            Filter = Tr("Bloom 보드 패키지|*.bloomboard|모든 파일|*.*", "Bloom board package|*.bloomboard|All files|*.*"),
        };
        if (dialog.ShowDialog(this) != true) return;

        try
        {
            BoardSession imported = manager.Store.ImportPackage(dialog.FileName, manager.ActorId);
            string newId = imported.Id;
            imported.Close();
            Open(manager, newId, viewerHtmlProvider);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Log.Error("board import package", e);
            ConfirmWindow.Tell(this, Tr("불러오기 실패", "Import failed"), Tr("보드 패키지를 불러오지 못했습니다.", "Could not import the board package."));
        }
    }

    private static string SanitizeFileName(string? raw)
    {
        string title = string.IsNullOrWhiteSpace(raw) ? "board" : raw.Trim();
        char[] invalid = Path.GetInvalidFileNameChars();
        string cleaned = new([.. title.Select(ch => Array.IndexOf(invalid, ch) >= 0 ? '_' : ch)]);
        return string.IsNullOrWhiteSpace(cleaned) ? "board" : cleaned;
    }

    /// A shared board is closed only once the user agrees to stop sharing it. The question is asked after this event,
    /// so a close that comes from elsewhere meanwhile (CloseAll, the board deleted) still goes through.
    private void OnWindowClosing(object? sender, CancelEventArgs e)
    {
        if (closeConfirmed || closingAll || OffScreenForQa || !manager.IsShared(state.BoardId)) return;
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

    /// Writes whatever is still being typed: a card or comment on the board, a live card's box, the board's name, the
    /// document view.
    private void CommitPendingEdits()
    {
        try
        {
            if (inlineEditor.IsEditing) inlineEditor.CommitAndClose();
            uiCards.Flush();
            chatBubble.Panel.FlushSurfaces();
            headerBar.CommitPendingEdit();
            documentView.CommitPending();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ObjectDisposedException or KeyNotFoundException)
        {
            Log.Error("board commit on close", ex);
        }
    }

    /// The board goes with its window, so no share or AI run is left going with nothing to show it. The UI thread is
    /// not held while the share comes down; a window opened for the board meanwhile keeps it open.
    private static async Task ReleaseBoardAsync(BoardManager manager, string boardId)
    {
        try
        {
            manager.Ai.StopBoard(boardId);
            await manager.StopShareAsync(boardId);
            lock (WindowsGate)
                if (OpenWindows.ContainsKey(boardId)) return;
            await manager.CloseAsync(boardId);
        }
        catch (Exception e)
        {
            Log.Error("board close", e);
        }
    }

    private void OnWindowClosed(object? sender, EventArgs e)
    {
        if (closed) return;
        CommitPendingEdits(); // first: the controls that hold the text are disposed below
        closed = true;

        lock (WindowsGate)
        {
            if (OpenWindows.TryGetValue(state.BoardId, out var current) && ReferenceEquals(current, this))
                OpenWindows.Remove(state.BoardId);
        }

        aiToastTimer.Stop();
        leaseTimer.Stop();
        leaseTimer.Tick -= OnLeaseExpired;

        Theme.Changed -= OnThemeChanged;
        Loaded -= OnFirstLoaded;
        Closing -= OnWindowClosing;

        state.FocusItemRequested -= OnFocusItemRequested;
        state.EditItemRequested -= OnEditItemRequested;
        state.EditCommentRequested -= OnEditCommentRequested;
        state.OpenInDocViewRequested -= OnOpenInDocViewRequested;
        state.ViewportChanged -= OnViewportChanged;
        state.UiModeChanged -= SyncUiMode;
        state.SnapshotChanged -= SyncWindowTitle;

        manager.Changed -= OnManagerChanged;
        manager.BoardClosed -= OnBoardClosed;
        manager.LeaseChanged -= OnLeaseChanged;
        manager.AiBatchApplied -= OnAiBatchApplied;
        manager.CursorMoved -= OnCursorMoved;
        manager.AssetArrived -= OnAssetArrived;

        headerBar.Dispose();
        toolPill.Dispose();
        outlinePopover.Dispose();
        sharePopover.Dispose();
        notices.Dispose();
        documentView.Dispose();
        stageGrid.SizeChanged -= OnStageSized;
        chatBubble.SizeChanged -= OnChatSized;
        chatBubble.IsVisibleChanged -= OnChatShown;
        workFloat.Dispose();
        chatBubble.Dispose();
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

        UnregisterPolicyApproversIfUnused(manager);
        if (!closingAll) _ = ReleaseBoardAsync(manager, state.BoardId);
    }

    private static void RegisterPolicyApprovers(BoardManager manager)
    {
        lock (WindowsGate)
        {
            if (!PolicyRegistered.Add(manager)) return;
            manager.McpPolicy.ApproveDestructive = DestructiveApprover;
            manager.McpPolicy.ApproveLocalAssets = LocalAssetsApprover;
        }
    }

    private static void UnregisterPolicyApproversIfUnused(BoardManager manager)
    {
        lock (WindowsGate)
        {
            if (OpenWindows.Values.Any(w => ReferenceEquals(w.manager, manager))) return;
            if (!PolicyRegistered.Remove(manager)) return;
            if (ReferenceEquals(manager.McpPolicy.ApproveDestructive, DestructiveApprover))
                manager.McpPolicy.ApproveDestructive = null;
            if (ReferenceEquals(manager.McpPolicy.ApproveLocalAssets, LocalAssetsApprover))
                manager.McpPolicy.ApproveLocalAssets = null;
        }
    }

    private static Task<bool> ApproveDestructiveAsync(BoardDeleteAsk ask, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Task.FromResult(false);
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return Task.FromResult(false);

        return dispatcher.InvokeAsync(() =>
        {
            string title = ask.DeleteBoard
                ? Tr("보드 삭제 승인", "Approve board deletion")
                : Tr("대량 삭제 승인", "Approve bulk deletion");
            string body = string.IsNullOrWhiteSpace(ask.Reason)
                ? Tr($"AI가 항목 {ask.ItemIds.Count}개를 삭제하려고 합니다.", $"AI wants to delete {ask.ItemIds.Count} items.")
                : ask.Reason;
            return AskApproval(ask.BoardId, title, body, Tr("삭제 허용", "Allow delete"), ButtonTone.Danger, ct);
        }, DispatcherPriority.Normal, ct).Task;
    }

    private static Task<bool> ApproveLocalAssetsAsync(string boardId, IReadOnlyList<string> assetPaths, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return Task.FromResult(false);
        Dispatcher? dispatcher = Application.Current?.Dispatcher;
        if (dispatcher is null || dispatcher.HasShutdownStarted) return Task.FromResult(false);

        return dispatcher.InvokeAsync(() =>
        {
            string names = string.Join(", ", assetPaths.Take(4).Select(Path.GetFileName));
            if (assetPaths.Count > 4) names += Tr($" 외 {assetPaths.Count - 4}개", $" and {assetPaths.Count - 4} more");
            string body = Tr(
                $"AI가 공유 보드에 이 PC의 파일({names})을 추가하려고 합니다. 다른 참가자에게도 보입니다.",
                $"AI wants to add files from this PC ({names}) to this shared board. Everyone on this board can see them.");
            return AskApproval(boardId, Tr("PC 파일 추가 확인", "Add files from this PC?"), body, Tr("첨부 허용", "Allow upload"), ButtonTone.Accent, ct);
        }, DispatcherPriority.Normal, ct).Task;
    }

    /// An MCP approval, asked on the UI thread. When the call that asks is given up, the question is closed (which
    /// answers 취소) and nothing is allowed.
    private static bool AskApproval(string boardId, string title, string body, string allow, ButtonTone tone, CancellationToken ct)
    {
        if (ct.IsCancellationRequested) return false;
        // a QA run has no one to answer, and puts nothing on the screen
        if (OffScreenForQa && ConfirmWindow.QaAnswer is null) return false;

        Dispatcher dispatcher = Dispatcher.CurrentDispatcher;
        // the question about to open is the first one that is not there now
        var already = Application.Current.Windows.OfType<ConfirmWindow>().ToHashSet();
        bool asking = true;
        MessageBoxResult answer;
        using (ct.Register(() => dispatcher.BeginInvoke(() =>
        {
            if (asking) Application.Current?.Windows.OfType<ConfirmWindow>().FirstOrDefault(w => !already.Contains(w))?.Close();
        })))
        {
            try
            {
                answer = ConfirmWindow.Ask(
                    FindOwnerWindow(boardId),
                    title,
                    body,
                    MessageBoxResult.Cancel,
                    (allow, MessageBoxResult.OK, tone),
                    (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain));
            }
            finally
            {
                asking = false;
            }
        }
        return answer == MessageBoxResult.OK && !ct.IsCancellationRequested;
    }

    /// The window a question belongs to: the board's, else any board's; none for QA's off-screen windows.
    private static Window? FindOwnerWindow(string boardId)
    {
        if (OffScreenForQa) return null;
        lock (WindowsGate)
        {
            if (OpenWindows.TryGetValue(boardId, out var win) && !win.closed && win.IsVisible) return win;
            return OpenWindows.Values.FirstOrDefault(w => !w.closed && w.IsVisible);
        }
    }
}
