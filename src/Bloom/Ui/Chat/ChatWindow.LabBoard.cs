using System.Collections.Generic;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The lab side and Bloom Board: jobs a board starts from its cards (made, filled and started here), stopped from the
/// board's task card, and the top line's 보드로 보내기, which places the shown job's results on a board.
internal sealed partial class ChatWindow
{
    private SmoothBorder? labBoardKey;

    /// A board's 실험실로 보내기: a fresh session of `kind` shown with `files` as its inputs, started at once when the
    /// kind runs without questions → the session and whether it started; null when the lab is off or the screen took
    /// none of the files (it stays on 새 작업 with a notice).
    public (LabSession Session, bool Started)? StartFromBoard(LabKind kind, IReadOnlyList<string> files)
    {
        if (!Settings.Current.LabOn) return null;
        if (!labSide) SetSide(true, show: false);
        LeaveView();
        var view = LabViews.Create(LabStore.New(kind), this);
        ShowView(view);
        if (files.Count == 0 || !view.Accept(files))
        {
            ShowToast(NotTaken);
            return null;
        }
        return (view.Session, view.StartNow());
    }

    /// Stops the session's run, on screen or kept running off it; nothing when it doesn't run.
    public void StopLabSession(string sessionId)
    {
        if (labView?.Session.Id == sessionId) labView.Stop();
        else if (labRunning.TryGetValue(sessionId, out var off)) off.Stop();
    }

    /// 보드로 보내기 on the top line while the shown session has a result and 보드 is on (설정 › 기능); asked again with
    /// the line, which every save of the shown session redraws, so it comes and goes with the results.
    private SmoothBorder? LabBoardKey(LabView v)
    {
        if (v.Session.Results.Count == 0 || !Features.On("board")) return null;
        return labBoardKey ??= StudioLook.Key(G.Board, Tr("보드로 보내기", "Send to board"), _ => SendLabToBoard(), tile: true);
    }

    private void SendLabToBoard()
    {
        if (labView is not { } v) return;
        if (host.SendLabToBoard(v.Session) is { Count: 0 }) ShowToast(Tr("보드에 놓을 결과가 없습니다.", "No results to place on the board."));
    }
}
