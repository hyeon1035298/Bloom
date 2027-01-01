using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Mcp;

namespace Bloom.Ui.Board;

/// What the page answers: its keys, the requests of its own parts, and the board's events.
internal sealed partial class BoardPage
{
    private const string PeerCursorColor = "#1F6FB0";

    // ── keys and presses ────────────────────────────────────────────────────────────────────────

    /// The window's keys, before whatever has the focus gets them.
    public void OnKey(KeyEventArgs e)
    {
        if (disposed || !IsEnabled) return; // not enabled: its board is being deleted
        if (headerBar.HandleKey(e.Key) || toolRow.HandleKey(e.Key) || surface.HandleMenuKey(e.Key))
        {
            e.Handled = true;
            return;
        }
        if (e.Key == Key.Escape && StepBack())
        {
            e.Handled = true;
            return;
        }

        // typing in a text box or a live card's controls is never taken for a shortcut
        if (Keyboard.FocusedElement is TextBoxBase or LevelSlider || e.OriginalSource is TextBoxBase or LevelSlider || surface.IsFromLiveCard(e.OriginalSource)) return;
        // Only the board's unmodified tool letters belong to it when the IME has the key.
        var mods = Keyboard.Modifiers;
        var key = e.Key == Key.ImeProcessed && mods == ModifierKeys.None && e.ImeProcessedKey is >= Key.A and <= Key.Z ? e.ImeProcessedKey : e.Key;
        if (Shortcut(key, mods)) e.Handled = true;
    }

    /// Esc: the last thing opened closes, else the tool goes back to 선택. False when there is nothing of that.
    private bool StepBack()
    {
        if (toolRow.DrawerOpen) toolRow.CloseDrawer();
        else if (state.SharePopoverOpen) state.SetSharePopoverOpen(false);
        else if (inlineEditor.IsEditing) inlineEditor.Cancel();
        else if (state.Tool != BoardTool.Select) state.SetTool(BoardTool.Select);
        else return false;
        return true;
    }

    private bool Shortcut(Key key, ModifierKeys mods)
    {
        switch (mods)
        {
            case ModifierKeys.Control:
                switch (key)
                {
                    case Key.Z:
                        state.Undo();
                        return true;
                    case Key.Y:
                        state.Redo();
                        return true;
                    case Key.D0 or Key.NumPad0:
                        surface.ZoomTo(1);
                        return true;
                    case Key.D1 or Key.NumPad1:
                        surface.FitToContent(false);
                        return true;
                }
                return false;
            case ModifierKeys.Control | ModifierKeys.Shift when key == Key.Z:
                state.Redo();
                return true;
            // the name of the frame that is chosen, or the board's own
            case ModifierKeys.None when key == Key.F2 && state.SelectedItemIds.Count == 0:
                if (state.ViewMode == BoardViewMode.Board && state.SelectedFrameId is { } frame) state.RequestEditFrame(frame);
                else headerBar.BeginTitleEdit();
                return true;
            case ModifierKeys.None when state.ViewMode == BoardViewMode.Board && BoardToolRow.ToolOf(key) is { } tool:
                state.SetTool(tool);
                return true;
            default:
                return false;
        }
    }

    // ── the parts ───────────────────────────────────────────────────────────────────────────────

    private void OnChatWanted() => RoomChanged?.Invoke();

    private void OnFirstLoaded(object sender, RoutedEventArgs e)
    {
        Loaded -= OnFirstLoaded;
        if (!disposed && state.ViewMode == BoardViewMode.Board) surface.FitToContent(false);
    }

    private bool chatWasOpen;

    private void SyncUiMode()
    {
        if (disposed) return;
        bool isDoc = state.ViewMode == BoardViewMode.Document;
        if (isDoc && inlineEditor.IsEditing) inlineEditor.CommitAndClose();
        if (!isDoc && documentView is { Visibility: Visibility.Visible }) documentView.CommitPending();

        boardStage.Visibility = isDoc ? Visibility.Collapsed : Visibility.Visible;
        if (isDoc) DocumentView.Visibility = Visibility.Visible;
        else if (documentView is not null) documentView.Visibility = Visibility.Collapsed;
        if (chatWasOpen == state.ChatOpen) return;
        chatWasOpen = state.ChatOpen;
        RoomChanged?.Invoke();
    }

    private void OnSnapshotChanged()
    {
        if (!state.Session.Unsaved) closeRefused = false;
        TitleChanged?.Invoke();
    }

    /// The first picture chosen alone brings its line; from then on the line looks after itself.
    private void OnSelectionChanged()
    {
        if (!disposed && imageLine is null && state.LonePicture is not null) _ = PictureLine;
    }

    private void OnFocusItemRequested(string itemId)
    {
        if (disposed) return;
        if (state.ViewMode != BoardViewMode.Board) state.SetViewMode(BoardViewMode.Board);
        // placed from outside a moment ago: the refresh OnManagerChanged queued hasn't run yet
        if (state.FindLiveItem(itemId) is null) state.RefreshSnapshot();
        surface.FocusItem(itemId);
    }

    private void OnEditItemRequested(string itemId)
    {
        if (!disposed && state.FindLiveItem(itemId) is { } item) inlineEditor.BeginEditItem(item);
    }

    private void OnEditFrameRequested(string frameId)
    {
        if (!disposed) inlineEditor.BeginEditFrame(frameId);
    }

    private void OnEditCommentRequested(string commentId)
    {
        if (!disposed && state.Doc.Comments.Find(c => c.Id == commentId) is { } comment) inlineEditor.BeginEditComment(comment);
    }

    private void OnOpenInDocViewRequested(string itemId)
    {
        if (!disposed) DocumentView.FocusMarkdownItem(itemId);
    }

    private void OnViewportChanged()
    {
        if (!disposed && inlineEditor.IsEditing) inlineEditor.SyncPosition();
    }

    // ── the board, from any thread ──────────────────────────────────────────────────────────────

    private void OnUi(string boardId, Action run)
    {
        if (disposed || boardId != state.BoardId) return;
        _ = Dispatcher.BeginInvoke(() =>
        {
            if (!disposed) run();
        });
    }

    private void OnManagerChanged(BoardChanged changed)
    {
        // a local change made outside the window (a picture or lab results sent to this open board) is shown too
        if (changed.Source == BoardChangeSource.Local && state.ApplyingOwnOps) return;
        if (changed.Source == BoardChangeSource.Ai) OnUi(changed.BoardId, () => surface.RefreshCards(changed.Ops));
        else OnUi(changed.BoardId, state.RefreshSnapshot);
    }

    private void OnLeaseChanged(BoardLeaseChanged lease) => OnUi(lease.BoardId, () =>
    {
        state.UpdateLease(lease.ItemId, lease.Lease);
        ScheduleLeaseExpiry();
    });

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
        if (disposed) return;
        surface.Invalidate();
        documentView?.RefreshLease();
        ScheduleLeaseExpiry();
    }

    private void OnCursorMoved(BoardCursorMoved moved) => OnUi(moved.BoardId, () =>
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        state.UpdateRemoteCursor(new BoardRemoteCursor(moved.PeerId, moved.Nick, PeerCursorColor, moved.X, moved.Y, now));
        if (moved.Laser is { } press) state.AddRemoteLaserDot(new BoardLaserDot(moved.X, moved.Y, now, press, moved.PeerId));
    });

    /// A guest's picture finished arriving: the cards that were waiting for it are drawn again.
    private void OnAssetArrived(string boardId) => OnUi(boardId, surface.Invalidate);

    private void OnAiBatchApplied(BoardUndoNotice notice) => OnUi(notice.BoardId, () =>
    {
        state.RefreshSnapshot();
        string words = string.IsNullOrWhiteSpace(notice.Summary)
            ? Tr($"AI가 항목 {notice.AffectedCount}개를 추가했습니다.", $"AI added {notice.AffectedCount} items.")
            : notice.Summary;
        toast.Show(words, manager.CanUndoAiBatch(state.BoardId, notice.BatchId) ? () => TakeBack(notice.BatchId) : null);
    });

    private void TakeBack(string batchId)
    {
        if (disposed) return;
        manager.UndoAiBatch(state.BoardId, batchId);
        state.RefreshSnapshot();
    }
}
