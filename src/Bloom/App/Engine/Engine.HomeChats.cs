using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The home's 최근 AI 채팅 block: the latest AI chats, each with its AI's mark, its title and when it was last used, or that
/// it waits for an answer. What the row has no room for (its group, T3, how its last answer starts) is in its tooltip.
internal sealed partial class Engine
{
    private Section ChatsBlock()
    {
        var block = new Section(Home.Name("threads"));
        foreach (var t in host.Chats.Threads.Take(DayList.Limit)) block.Items.Add(FromChat(t));
        return block;
    }

    private ResultItem FromChat(ChatThread t)
    {
        bool waits = WaitsForUser(t);
        return new ResultItem
        {
            Id = "thread:" + t.Id,
            Kind = ItemKind.Thread,
            Title = t.Title,
            Accessory = waits ? TaskTone.Reply : Ago(DateTimeOffset.FromUnixTimeMilliseconds(t.Updated).LocalDateTime),
            AccessoryWarn = waits,
            Tip = ChatTip(t),
            Icon = IconSpec.AiOf(AiMark.KindOf(t.Model)),
            PrimaryLabel = Tr("열기", "Open"),
            StayOpen = true,
            Run = () => host.OpenChat(t),
            MoreActions = () => new List<ActionItem>
            {
                new() { Title = Tr("대화 삭제", "Delete chat"), Glyph = G.Delete, Danger = true, StayOpen = true, Run = () => host.AskDeleteThread(t) },
            },
        };
    }

    /// Whether a chat has stopped for the user: a question, or something it may do only with a yes.
    internal static bool WaitsForUser(ChatThread t) => Waits(t);

    private string? ChatTip(ChatThread t)
    {
        var lines = new List<string>();
        string from = string.Join(", ", new[] { AiModels.IsT3(t.Model) ? "T3 Code" : null, host.Chats.GroupOf(t)?.Name }.OfType<string>());
        if (from.Length > 0) lines.Add(from);
        if (t.Preview is { Length: > 0 } answer) lines.Add(answer);
        return lines.Count > 0 ? string.Join("\n", lines) : null;
    }
}
