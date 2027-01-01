using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Notices
{
    /// One lifetime per wait, even when the same session leaves a wait and starts another between two replies.
    /// The poller rechecks a visible Run Card until the wait ends or Bloom takes it. No polling after a dismissal.
    private sealed class WaitState(AgentTask turn)
    {
        public AgentTask Turn { get; } = turn;
        public Notice? Card;
        public string? RequestId;
        public bool Busy, Delivered, Answering;
    }

    private static readonly Dictionary<string, WaitState> waits = new();

    private static void BeginWait(AgentTask turn)
    {
        var state = new WaitState(turn);
        waits[turn.Key] = state;
        _ = RouteWait(state);
    }

    private static bool Active(WaitState state)
    {
        var t = state.Turn;
        return waits.GetValueOrDefault(t.Key) == state && Settings.Current.Notices && !approving.ContainsKey(t.Key)
            && last.TryGetValue(t.Key, out var now) && now.Waiting && SameTurn(t, now);
    }

    private static async Task RouteWait(WaitState state)
    {
        if (state.Delivered || state.Busy || !Active(state)) return;
        state.Busy = true;
        var t = state.Turn;
        try
        {
            bool recheck = state.Card is not null;
            if (state.Card is null)
            {
                var n = new Notice("waiting", t.Tool, t.Title, t.Wants, t.Key, Click: Jump(t), State: WaitTone.Approval);
                try
                {
                    if (await T3Session(t.Key) is { } session && Active(state)
                        && await Task.Run(() => T3Agent.Question(session, CancellationToken.None)) is { } asked && Settings.Current.T3Link)
                    {
                        state.RequestId = asked.RequestId;
                        n = n with
                        {
                            State = WaitTone.Reply,
                            Detail = null,
                            Badge = "T3",
                            Questions = new CardQuestions(asked.Items, given => _ = AnswerT3(state, session, given)),
                            Buttons = [(Tr("T3에서 열기", "Open in T3"), () => ToSession(session, null))],
                        };
                    }
                }
                catch (Exception e)
                {
                    Log.Error("notice question", e); // the session can still be opened
                }
                if (!Active(state)) return;
                state.Card = n;
                NoticeLog.Wait(t.Key, n.LogHead, n.Title, n.Detail, n.Click, t.Tool, question: n.Questions is not null);
            }
            if (!Settings.Current.NoticeWaiting)
            {
                state.Delivered = true;
                return;
            }
            string phase = state.Card.Questions is null ? "waiting" : "question";
            if (await RunCardLink.Shows(t, phase, recheck, state.RequestId) || !Active(state)) return;
            // A full-screen app can temporarily keep both surfaces away. Try again on the next ordinary poll.
            state.Delivered = !Settings.Current.NoticeWaiting || Show(state.Card);
        }
        catch (Exception e)
        {
            Log.Error("notice waiting", e);
        }
        finally
        {
            state.Busy = false;
        }
    }

    /// A reply for a previous question must not clear or revive the next one in the same session.
    private static async Task AnswerT3(WaitState state, string session, IReadOnlyDictionary<string, string> given)
    {
        if (!Active(state) || state.Answering) return;
        state.Answering = true;
        var t = state.Turn;
        var sent = await Task.Run(() => T3Agent.Answer(session, given, CancellationToken.None, state.RequestId));
        if (!sent.Ok) Result(false, Head(t.Tool, Tr("질문", "Question")), t.Title, SentNote(sent));
        if (!Active(state)) return;
        Settled(t.Key);
        if (!sent.Ok && sent.How != "no-question") BeginWait(last[t.Key]);
    }
}
