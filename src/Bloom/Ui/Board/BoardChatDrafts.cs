using System;
using System.Collections.Generic;

namespace Bloom.Ui.Board;

/// What was typed in a board's two chat fields and not sent when the board was left, for the next time it is shown. In
/// memory only, gone with Bloom. UI thread.
internal static class BoardChatDrafts
{
    private static readonly Dictionary<string, Draft> Kept = new(StringComparer.Ordinal);

    public static Draft? Of(string boardId) => Kept.GetValueOrDefault(boardId);

    /// The fields as they are left: nothing in them, nothing kept.
    public static void Keep(string boardId, Draft draft)
    {
        ArgumentNullException.ThrowIfNull(draft);
        if (draft.Empty) Kept.Remove(boardId);
        else Kept[boardId] = draft;
    }

    /// `Prompt` with the cards sent to the AI for it, `Message` with the card an @ in it was picked for.
    internal sealed record Draft(string Prompt, IReadOnlyList<string> SentCards, string Message, string? MentionId, string? MentionLabel)
    {
        public bool Empty => string.IsNullOrWhiteSpace(Prompt) && string.IsNullOrWhiteSpace(Message) && SentCards.Count == 0;
    }
}
