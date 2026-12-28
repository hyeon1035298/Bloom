using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Bloom.Core;
using Bloom.Lab;

namespace Bloom.Ui;

/// What is sent from the lab's ask line (StudioAskBar): the words go into the job's 작업 기록 and to its screen
/// (LabView.FollowUp), which asks the session's AI with the result in hand and changes it in place; the short reply
/// shows above the line. While the screen runs or answers, the send key is ■ (정지).
internal sealed partial class ChatWindow
{
    private readonly List<string> labFiles = new();
    private CancellationTokenSource? labCts;

    /// The words (and the files waiting) to the screen, with what is chosen on it said before them.
    private async void LabSend(string text)
    {
        if (labView is not { } v || labCts is not null || v.Busy) return;
        var files = labFiles.ToList();
        labFiles.Clear();
        var chosen = v.Chosen;
        var chat = LabChat.Of(v.Session);
        chat.User(chosen is null ? text : $"‘{chosen.Label}’ {text}".TrimEnd(), files);
        using var cts = new CancellationTokenSource();
        labCts = cts;
        studio?.PaintBar();
        try
        {
            chat.Reply(await v.FollowUp(chosen is null ? text : chosen.About + "\n" + text, files, cts.Token));
        }
        catch (OperationCanceledException)
        {
            // 정지: the screen keeps what it had, the history shows the step stopped
        }
        catch (Exception e)
        {
            Log.Error("lab follow-up", e);
            chat.Reply(Tr("AI에게 보내지 못했습니다. 다시 시도하세요.", "Could not send to the AI. Please try again."), failed: true);
        }
        finally
        {
            if (ReferenceEquals(labCts, cts)) labCts = null;
            LetEnded(v.Session.Id); // another job was opened while it answered
            studio?.PaintBar();
        }
    }

    /// 정지: the question asked from the ask line and the screen's own run.
    private void LabStop()
    {
        labCts?.Cancel();
        labView?.Stop();
        studio?.PaintBar();
    }
}
