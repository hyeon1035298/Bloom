using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Board.App;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Ui.Board;

/// The launcher's board view: a room (BoardRoom) as in a board window, with the view's own buttons over its head
/// (LauncherBoard.Head.cs). The room lasts one visit. A page that is left closes with its board, saved, unless something
/// goes on with it: it is shared, its AI is answering, or its last edit could not be written. Such a page is kept, looked
/// at again now and then, and shown again when its board is.
internal sealed partial class LauncherBoard : Grid, IBoardPlace
{
    private static readonly TimeSpan KeptCheck = TimeSpan.FromSeconds(10);

    private readonly Func<string> viewerHtmlProvider;
    private readonly LauncherBoardActions actions;
    private readonly List<BoardPage> kept = [];
    private readonly DispatcherTimer check;
    private BoardRoom? room;

    /// The boards BoardClosed is listened to on: clearing the boards makes another manager.
    private BoardManager? watched;

    public LauncherBoard(Window window, Func<string> viewerHtmlProvider, LauncherBoardActions actions)
    {
        Window = window;
        this.viewerHtmlProvider = viewerHtmlProvider;
        this.actions = actions;
        check = new DispatcherTimer(KeptCheck, DispatcherPriority.Background, (_, _) => CheckKept(), Dispatcher) { IsEnabled = false };
        BuildHead();
        SizeChanged += (_, _) => FitHead();
    }

    public Window Window { get; }

    public BoardRoom? Room => room;

    public bool KeepsBehind => true;

    /// The board kept last; null when none is.
    public string? KeptId => kept.LastOrDefault()?.BoardId;

    public bool Keeps(string boardId) => kept.Exists(p => p.BoardId == boardId);

    /// Shows a board, going on with the page kept of it. False when a board window has it: that one comes forward. Throws
    /// what opening a board does.
    public bool Show(BoardManager manager, string boardId)
    {
        if (BoardOwners.PlaceOf(boardId) is { } other && !ReferenceEquals(other, this))
        {
            other.BringForward();
            return false;
        }
        if (room is not null)
        {
            room.ShowBoard(boardId);
            return true;
        }
        Watch(manager);
        var page = TakeBack(boardId) ?? new BoardPage(manager, boardId, viewerHtmlProvider);
        room = new BoardRoom(manager, this, page, viewerHtmlProvider, keepsFold: false);
        BoardOwners.Take(page, this);
        Children.Insert(0, room);
        room.Restyle();
        DressHead();
        return true;
    }

    /// The view is left, or hidden with the launcher. True when its page is kept. That its last edit could not be written is
    /// said on a card: nothing of the board is seen any more.
    public bool Leave()
    {
        if (room is not { } last) return false;
        var page = last.Page;
        bool written = last.CommitPendingEdits();
        bool open = page.State.Manager.IsOpen(page.BoardId), keep = open && (!written || BoardRoom.IsBusy(page));
        if (open && !written)
            Notices.Result(false, Tr("보드", "Board"), Tr("변경 내용을 저장하지 못했습니다", "Could not save the change"),
                Tr("저장될 때까지 계속 시도합니다. 그 전에 Bloom을 종료하면 변경 내용이 사라집니다.", "Bloom keeps trying until it is saved. If you quit before then, the change is lost."));
        TakeOutRoom();
        if (keep) SetAside(page);
        else Close(page);
        return keep;
    }

    private void TakeOutRoom()
    {
        if (room is not { } last) return;
        room = null;
        last.Close(kept: true);
        Children.Remove(last);
    }

    /// A page no room has any more closes, and its board with it.
    private static void Close(BoardPage page)
    {
        long updatedAt = page.State.Doc.Meta.UpdatedAt;
        page.Dispose();
        BoardOwners.LetGo(page);
        if (!BoardOwners.ClosingAll) _ = BoardOwners.ReleaseAsync(page.State.Manager, page.BoardId, updatedAt);
    }

    public void SetAside(BoardPage page)
    {
        kept.Add(page);
        check.Start();
    }

    public BoardPage? TakeBack(string boardId)
    {
        var page = kept.Find(p => p.BoardId == boardId);
        if (page is not null) kept.Remove(page);
        return page;
    }

    /// The shown board's page leaves the view empty: the launcher goes home.
    public BoardPage? GiveUp(string boardId)
    {
        if (TakeBack(boardId) is { } behind) return behind;
        if (room is not { } last || last.ShownId != boardId) return null;
        TakeOutRoom();
        actions.Home();
        return last.Page;
    }

    /// The pages whose reason to be kept is over close.
    internal void CheckKept()
    {
        foreach (var page in kept.ToList())
        {
            if (!page.CommitPendingEdits() || BoardRoom.IsBusy(page)) continue;
            kept.Remove(page);
            Close(page);
        }
        if (kept.Count == 0) check.Stop();
    }

    public void BringForward()
    {
        if (BoardWindow.OffScreenForQa) return;
        Unattended.Activate(Window);
        Win32.ForceForeground(new WindowInteropHelper(Window).Handle);
    }

    public void CloseBoards()
    {
        foreach (var page in kept.ToList()) Close(page);
        kept.Clear();
        check.Stop();
        if (room is not { } last) return;
        TakeOutRoom();
        Close(last.Page);
        actions.Home();
    }

    private void Watch(BoardManager manager)
    {
        if (ReferenceEquals(watched, manager)) return;
        if (watched is not null) watched.BoardClosed -= OnBoardClosed;
        watched = manager;
        manager.BoardClosed += OnBoardClosed;
    }

    /// The board was closed from elsewhere (deleted in a board window, by the board MCP): its page goes.
    private void OnBoardClosed(string boardId) => Dispatcher.BeginInvoke(() =>
    {
        if (watched?.IsOpen(boardId) == true) return; // open again by now
        if (room?.ShownId == boardId) actions.Home();
        else if (TakeBack(boardId) is { } page) Close(page);
    });

    /// A key, before whatever has the focus gets it.
    public void OnKey(KeyEventArgs e) => room?.OnKey(e);

    public void OnPress(MouseButtonEventArgs e) => room?.OnPress(e);

    /// The keyboard on the board itself, or in the document view while that shows.
    public void FocusBoard()
    {
        if (room?.Page is not { } page) return;
        if (page.Surface.IsVisible) page.Surface.Focus();
        else page.MoveFocus(new TraversalRequest(FocusNavigationDirection.First));
    }

    public void Restyle()
    {
        room?.Restyle();
        DressHead();
    }
}
