using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The token blocks of the home (토큰 사용량, 토큰 그래프, 모델별 사용량, 세션별 사용량): one snapshot each from
/// TokenStats, for the span the block keeps (HomeWidget.Period).
internal sealed partial class Engine
{
    private Section TokenBlock(HomeWidget w, bool preparing, HomeWidget? sessions)
    {
        if (!preparing && !w.Collapsed) TokenStats.Look();
        string? note = TokenStats.Indexing is { } done ? Tr($"세는 중 {Percent(done)}%", $"Counting {Percent(done)}%")
            : TokenStats.Counted is { } counted ? Ago(counted) : null;
        string key = w.Key;
        var block = new Section(Home.Name(key), note) { Reload = TokenStats.Refresh };
        if (w.Collapsed) return block;

        // Whichever block comes first builds the period once, with details only if a session list shares it.
        var period = PeriodOf(w.Period);
        int limit = sessions is not null && PeriodOf(sessions.Period) == period ? Ui.TokenViews.SessionLimit(Home.Count(sessions)) : 0;
        var view = TokenStats.Query(period, limit);
        int rows = Home.Count(w);
        void Pick(TokenPeriod to)
        {
            Home.SetPeriod(key, to.ToString());
            host.Window.Refresh(true);
        }
        bool none = TokenStats.NoLogs;
        bool counting = TokenStats.Indexing is not null || TokenStats.Counted is null; // the first count is not done
        // Don't build the same chart just to compare it with the one on screen. Session names and
        // links can change independently of the index, so keep checking the session list itself.
        if (key != "tokensessions" && TokenStats.SnapshotKey(view) is { } snapshot)
            block.WidgetKey = $"{snapshot}:{none}:{counting}";
        block.Widget = key switch
        {
            "tokenchart" => () => Ui.TokenViews.Chart(view, none, counting, Pick),
            "tokenmodels" => () => Ui.TokenViews.Models(view, none, counting, rows, Pick),
            "tokensessions" => SessionsWidget(view, none, counting, rows, Pick),
            _ => () => Ui.TokenViews.Summary(view, none, counting, Pick),
        };
        return block;
    }

    /// 세션별 사용량: the sessions it can show (its rows and the rest's tooltip) named here, on the UI thread, from the
    /// chats in memory: a Bloom chat by its session id and provider (ChatSide), a click opening that chat however long
    /// ago it was used (not Host.OpenChat, which starts a new chat past 30 minutes); a made-up Bloom session
    /// (TokenDemo) by its made-up chat name.
    private Func<System.Windows.FrameworkElement> SessionsWidget(TokenView view, bool none, bool counting, int rows, Action<TokenPeriod> pick)
    {
        int many = Math.Min(view.Sessions.Count, Ui.TokenViews.SessionLimit(rows));
        var named = new List<(string Name, Action? Open)>(many);
        for (int i = 0; i < many; i++)
        {
            var s = view.Sessions[i];
            var chat = s.Bloom ? ChatOf(s) : null;
            named.Add((Ui.TokenViews.SessionName(s, chat?.Title ?? (s.Bloom ? TokenDemo.ChatName(s.Id) : null)), chat is null ? null : () => OpenSessionChat(chat)));
        }
        return () => Ui.TokenViews.Sessions(view, named, none, counting, rows, pick);
    }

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
