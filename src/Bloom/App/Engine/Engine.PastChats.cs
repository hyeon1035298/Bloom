using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The quick AI's panel of earlier conversations (Ui\Launcher\PastChats.cs).
internal sealed partial class Engine
{
    /// How many of them the panel shows; the rest are in the whole list (Threads).
    private const int PastShown = 5;

    /// Whether a conversation waits for the user: a question, or a yes to something the AI wants to do.
    internal static bool Waits(ChatThread t) =>
        T3Chats.QuestionId(t) is not null || t.Archive is null && t.Messages.LastOrDefault() is { } last && (last.Asks.Count > 0 || last.Question is not null || last.ApprovalWait);

    /// The conversations but `current`, the ones that wait first and then as the list has them (the latest first).
    private IEnumerable<ChatThread> PastOf(ChatThread? current) =>
        host.Chats.Threads.Where(t => !ReferenceEquals(t, current)).OrderByDescending(Waits); // keeps the order of equals

    /// Whether there is any earlier conversation to show, and whether one of them waits.
    public (bool Any, bool Waiting) Past(ChatThread? current)
    {
        bool any = false;
        foreach (var t in host.Chats.Threads)
        {
            if (ReferenceEquals(t, current)) continue;
            any = true;
            if (Waits(t)) return (true, true);
        }
        return (any, false);
    }

    /// The panel's rows, `fit` of them at most: the conversations with their AI's mark and when they were used, the whole
    /// list when there are more, and a new one. What a row leaves out (the group, T3, how it went on) is in its Subtitle.
    public List<Section> PastChats(ChatThread? current, int fit, Action all)
    {
        var past = PastOf(current).ToList();
        int room = Math.Max(1, fit - 1); // the new one's row
        int shown = Math.Min(past.Count, Math.Min(PastShown, room));
        if (past.Count > shown) shown = Math.Max(1, Math.Min(shown, room - 1));
        var items = Threads("").SelectMany(s => s.Items).DistinctBy(i => i.Id).ToDictionary(i => i.Id);
        var chats = new Section(Tr("이전 대화", "Past Chats"));
        foreach (var t in past.Take(shown))
        {
            if (!items.TryGetValue("thread:" + t.Id, out var item)) continue;
            bool waits = Waits(t);
            item.Subtitle = string.Join("\n", new[] { item.Title, item.Accessory, item.Subtitle }.Where(s => s is { Length: > 0 }));
            item.Accessory = waits ? TaskTone.Reply : Ago(DateTimeOffset.FromUnixTimeMilliseconds(t.Updated).LocalDateTime);
            item.AccessoryWarn = waits;
            item.Icon = IconSpec.AiOf(AiMark.KindOf(t.Model));
            chats.Items.Add(item);
        }
        var rest = new Section(null);
        if (past.Count > chats.Items.Count)
            rest.Items.Add(new ResultItem { Id = "thread:all", Kind = ItemKind.Command, Title = Tr("모든 대화 보기", "Show All Chats"), AccessoryKeys = "Ctrl+L", Icon = IconSpec.Of(G.History), StayOpen = true, Run = all });
        rest.Items.Add(new ResultItem { Id = "thread:new", Kind = ItemKind.Ai, Title = Tr("새 대화", "New chat"), AccessoryKeys = "Ctrl+N", Icon = IconSpec.Of(G.Add), PrimaryLabel = Tr("시작", "Start"), StayOpen = true, Run = () => host.OpenChat(null) });
        return [chats, rest];
    }
}
