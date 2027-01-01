using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The token blocks of the home (토큰 사용량, 토큰 그래프, 모델별 사용량, 세션별 사용량): one snapshot each from
/// TokenStats, for the span the block keeps (HomeWidget.Period). The first three are drawn as one block where they stand
/// one after another in a column; settings have each of them apart, and in 홈 편집 each can be taken out of the one.
internal sealed partial class Engine
{
    /// One token block, or (`parts`: more than one) those drawn as one, in their order: the first one's span and place. A
    /// span picked there is kept for all of them.
    private Section TokenBlock(IReadOnlyList<HomeWidget> parts, bool preparing, HomeWidget? sessions)
    {
        var w = parts[0];
        if (!preparing && !glancing && !w.Collapsed) TokenStats.Look();
        string? note = TokensSampled ? null : TokenStats.Indexing is { } done ? Tr($"세는 중 {Percent(done)}%", $"Counting {Percent(done)}%")
            : TokenStats.Counted is { } counted ? Ago(counted) : null;
        // the numbers have the days and the models with them, whether or not those are blocks of their own
        var block = new Section(parts.Count > 1 || w.Key == Ui.TokenViews.Summary ? Tr("토큰", "Tokens") : Home.Name(w.Key), note) { Reload = TokenStats.Refresh };
        if (w.Collapsed) return block;

        // Whichever block comes first builds the period once, with details only if a session list shares it.
        var period = PeriodOf(w.Period);
        var view = TokensSampled ? TokenDemo.View(period) : TokenStats.Query(period, sessions is not null && PeriodOf(sessions.Period) == period ? Ui.HomeBlockView.ListMost : 0);
        var keys = parts.Select(p => p.Key).ToList();
        void Pick(TokenPeriod to)
        {
            HomeHistory.Step(w.Key, () =>
            {
                foreach (string key in keys) Home.SetPeriod(key, to.ToString());
            });
            host.Window.Refresh(true);
        }
        bool none = !TokensSampled && TokenStats.NoLogs;
        bool counting = !TokensSampled && (TokenStats.Indexing is not null || TokenStats.Counted is null); // the first count is not done
        var listed = w.Key == "tokensessions" ? SessionItems(view) : null;
        // Session names and links can change independently of the index, so the list is told apart by what it shows.
        block.WidgetKey = $"{none}:{counting}:" + (listed is not null ? string.Join('\u001e', listed.Select(i => i.Key)) : $"{TokenStats.SnapshotKey(view) ?? $"{view.Period} {view.Sum} {view.Cost}"}:{string.Join('+', keys)}");
        // the last 30 days, which a shorter period is measured against
        long? month = none || !keys.Contains(Ui.TokenViews.Summary) ? null
            : (period == TokenPeriod.Month ? view : TokensSampled ? TokenDemo.View(TokenPeriod.Month) : TokenStats.Query(TokenPeriod.Month, 0)).Sum.Total;
        Ui.TokenBlock.Fill(block, view, keys, listed, Ui.TokenViews.Nothing(view, none, counting), month);
        if (none) return block;
        Ui.TokenPeriods.On(block, view, Pick, near =>
        {
            var (list, now) = Ui.TokenViews.Periods(period, Pick);
            host.Window.Choose(Ui.TokenViews.PeriodWord, list, near, now);
        });
        block.ChoiceKey = $"{period} {Ui.TokenViews.Since(view)}";
        return block;
    }

    /// 세션별 사용량: the sessions it can show, named here, on the UI thread, from the chats in memory: a Bloom chat by its
    /// session id and provider (ChatSide), a click opening that chat however long ago it was used (not Host.OpenChat, which
    /// starts a new chat past 30 minutes); a made-up Bloom session (TokenDemo) by its made-up chat name.
    private List<Ui.TokenItem> SessionItems(TokenView view) => [.. view.Sessions.Take(Ui.HomeBlockView.ListMost).Select((s, i) =>
    {
        var chat = s.Bloom ? ChatOf(s) : null;
        return TokensSampled ? Ui.TokenViews.SessionItem(s, Ui.HomeSamples.Titles[i % Ui.HomeSamples.Titles.Length], null)
            : Ui.TokenViews.SessionItem(s, Ui.TokenViews.SessionName(s, chat?.Title ?? (s.Bloom ? TokenDemo.ChatName(s.Id) : null)), chat is null ? null : () => OpenSessionChat(chat));
    })];

    /// A session row's chat, still kept when clicked (deleted since the home was drawn: nothing).
    private void OpenSessionChat(ChatThread chat)
    {
        if (host.Chats?.Threads.Contains(chat) == true) host.Window.ShowChat(chat);
    }

    private ChatThread? ChatOf(TokenSession s) =>
        host.Chats?.Threads.FirstOrDefault(t => t.SessionId == s.Id && ChatSide(t.SessionProvider) == s.Provider);

    /// The token side ("claude", "codex") of a chat's session provider: none is Claude, ChatGPT is Codex, any other
    /// as it is.
    internal static string ChatSide(string? sessionProvider) => sessionProvider switch
    {
        null => "claude",
        "chatgpt" => "codex",
        _ => sessionProvider,
    };

    /// A block's kept span (HomeWidget.Period) by its name; anything else (none yet, a number, an older name) is the
    /// last 24 hours.
    internal static TokenPeriod PeriodOf(string? stored) =>
        Enum.TryParse<TokenPeriod>(stored, out var p) && Enum.IsDefined(p) && p.ToString() == stored ? p : TokenPeriod.Day;

    /// 0…1 as a whole percent, 99 at most until it is done (100% while still counting reads as finished).
    private static int Percent(double done) => Math.Min(99, (int)Math.Floor(done * 100));
}
