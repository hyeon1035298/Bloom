using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// Where an AI task stands, in the word and the colour of its dot: the same on its card, in the outline and in the work card.
internal static class BoardTaskState
{
    public static string Word(AiTaskStatus status) => status switch
    {
        AiTaskStatus.NeedsApproval => TaskTone.Approval,
        AiTaskStatus.Question => TaskTone.Reply,
        AiTaskStatus.Done => TaskTone.Done,
        AiTaskStatus.Failed => TaskTone.Failed,
        _ => TaskTone.Running,
    };

    /// Quiet while it runs by itself, amber while it waits for the user.
    public static Color Tint(AiTaskStatus status, BoardCanvasColors colors) => status switch
    {
        AiTaskStatus.NeedsApproval or AiTaskStatus.Question => colors.Warn,
        AiTaskStatus.Done => colors.Ok,
        AiTaskStatus.Failed => colors.Danger,
        _ => colors.TextFaint,
    };
}
