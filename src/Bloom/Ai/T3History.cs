using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace Bloom.Ai;

/// A Bloom-owned thread has two histories. Never replace the local one: it can contain older provider turns, files,
/// questions and failures that only Bloom knows about. Import complete turns after a proven common answer.
internal static class T3History
{
    // Only the saved conversation's catch-up needs earlier outcomes. Stock T3 allows at most 50.
    private const int RecentRuns = 50;

    internal static JsonObject ReadArgs(string id) => new()
    {
        ["threadId"] = id,
        ["view"] = "messages",
        ["limit"] = T3Chats.FollowItems,
        ["maxCharsPerItem"] = T3Chats.MaxChars,
        ["runLimit"] = RecentRuns,
    };

    /// Insert before the pending local message when this is the pre-send read, otherwise at the end.
    public static bool Append(ChatThread chat, T3Page page, int before)
    {
        if (chat.SessionProvider != "t3" || !AiModels.IsT3(chat.Model) ||
            page.Thread is not { Active: false, Pending: 0 } row || row.Id != chat.SessionId ||
            page.More || page.RunMismatch || before < 2 || before > chat.Messages.Count) return false;
        var items = page.Items.Where(i => i.Type is "user_message" or "assistant_message").ToList();
        int anchor = -1;
        if (chat.T3LastReply is { } id)
            anchor = items.FindLastIndex(i => i.Id == id && i.Status == "completed");
        else
        {
            // Older chats saved no T3 item ids. An exact, unique question/answer pair is the only safe match.
            var user = chat.Messages[before - 2];
            var answer = chat.Messages[before - 1];
            if (user.Role != "user" || answer.Role != "assistant" || answer.Error || answer.Text.Length == 0) return false;
            for (int i = 1; i < items.Count; i++)
            {
                if (items[i - 1] is not { Type: "user_message", Truncated: false } question ||
                    items[i] is not { Type: "assistant_message", Truncated: false } reply ||
                    question.Text != (user.Sent ?? user.Text) || reply.Text != answer.Text) continue;
                if (anchor >= 0) return false;
                anchor = i;
            }
        }
        if (anchor < 0 || anchor + 1 >= items.Count || items[anchor + 1].Type != "user_message") return false;
        var next = items.Skip(anchor + 1).ToList();
        if (next.Any(i => i.Status != "completed" || i.Truncated)) return false;
        var turns = new List<ChatMessage>();
        int start = 0;
        for (int i = 0; i < next.Count; i++)
        {
            // A stop and a new turn may both happen while the chat is closed. Split only at confirmed
            // stops: a choice in the same run can also produce two consecutive user messages.
            bool last = i == next.Count - 1;
            bool stopped = last ? T3Wire.StoppedStatus(row.Status)
                : next[i].RunId is { } run && next[i + 1].RunId != run && page.StoppedRuns?.Contains(run) == true;
            if (!last && !stopped) continue;
            var mirror = new T3Mirror();
            mirror.Take(next.GetRange(start, i - start + 1));
            turns.AddRange(mirror.Messages(false));
            start = i + 1;
            if (!stopped || turns.Count == 0) continue;
            if (turns[^1].Role == "user") turns.Add(new ChatMessage { Role = "assistant" });
            turns[^1].Fail(AiErrors.Stopped);
        }
        // A question answered in T3 or an add-on is another user item, sometimes immediately after the prompt.
        // Keep both in T3's order. Only import through a complete reply, never an outstanding question.
        if (turns.Count < 2 || turns[0].Role != "user" || turns[^1].Role != "assistant") return false;
        foreach (var turn in turns)
            turn.At = row.Updated == DateTime.MinValue ? chat.Updated : new DateTimeOffset(row.Updated).ToUnixTimeMilliseconds();
        chat.Messages.InsertRange(before, turns);
        chat.T3LastReply = next[^1].Id;
        return true;
    }
}
