using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui.Board;

namespace Bloom.App;

/// 디자인 실험실 and Bloom Board: the lab's side of the board's entry points (BoardManagerOptions' StartLab, OpenLab,
/// StopLab) and the lab bar's 보드로 보내기.
internal sealed partial class Host
{
    /// A board's 실험실로 보내기: a new session of `kind` with `files` as its inputs in the lab, started at once when the
    /// kind runs without questions → the session; null when the lab is off or the inputs were refused. A run that goes
    /// on by itself leaves the board in front (the lab window shows behind it, its task card follows the run); Type QA,
    /// which asks before it runs, a start that couldn't happen (what 시작 needs is missing, said on the screen) and
    /// refused inputs bring the lab window to the front. A board in the launcher is not hidden for the lab window: hiding
    /// would close it before its task card is placed. It hides like at any press outside, once the lab window has the focus.
    private LabSession? StartBoardLab(LabKind kind, IReadOnlyList<string> files)
    {
        if (!Settings.Current.LabOn) return null;
        var board = BoardOwners.ActivePlace?.Window;
        var w = ChatWindowShown(null, keepLauncher: ReferenceEquals(board, Window));
        var made = w.StartFromBoard(kind, files);
        if (made is { Started: true } && board is { IsVisible: true }) Front(board);
        else Front(w);
        return made?.Session;
    }

    /// A board's task card's 열기: that session's screen in the lab, as it was left.
    private void OpenLabSession(string sessionId)
    {
        if (LabStore.All().FirstOrDefault(s => s.Id == sessionId) is { } session) OpenExperiment(session);
    }

    /// A board's task card's 중지: that session's run stops, on screen or off it. No lab window: nothing runs.
    private void StopLabSession(string sessionId) => chatWindow?.StopLabSession(sessionId);

    /// The lab bar's 보드로 보내기: the session's results as a framed bundle on the board in front, else the latest, else a
    /// new one; the board opens with the frame in view → the ids placed (empty: nothing to place), null when it failed
    /// (said on a card).
    public IReadOnlyList<string>? SendLabToBoard(LabSession session)
    {
        if (session.Results.Count == 0) return [];
        string? target = RecentBoardId();
        try
        {
            target ??= Boards.Create(Tr("새 보드", "New Board")).Id;
            var placed = Boards.Lab.PlaceSession(target, session.Id);
            if (placed.Count == 0) return placed;
            OpenBoard(target)?.FocusItem(placed[0]); // the frame (FocusItem takes a frame's id as a card's)
            Log.Write("board: lab results sent");
            return placed;
        }
        catch (Exception e) when (e is KeyNotFoundException or IOException or UnauthorizedAccessException or BoardFileTooLargeException)
        {
            Log.Error("board send lab", e);
            BoardFailed(Tr("작업 결과를 보드로 보내지 못했습니다.", "Couldn't send the job's result to the board."));
            return null;
        }
    }
}
