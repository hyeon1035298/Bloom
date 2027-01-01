using System;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ai;

internal sealed partial class Chats
{
    /// Connects a new session's events to its conversation (SessionFor). Every handler is posted to the UI thread and acts
    /// only while `s` is still the conversation's session: a replaced or removed one's late events change nothing.
    private void Wire(ChatThread t, IChatSession s, string provider, AiAccount account)
    {
        bool IsCurrent() => sessions.TryGetValue(t.Id, out var current) && ReferenceEquals(current, s);
        ChatMessage? Current() => IsCurrent() && !finishing.ContainsKey(t.Id) && t.Messages.Count > 0 && t.Messages[^1].Role == "assistant" && t.Messages[^1].Streaming ? t.Messages[^1] : null;
        bool needBreak = false;
        // a Claude session resumed by id says its id with each turn's start (init); one that ends on its own before it ever
        // has could not resume it (Claude Code removes old sessions): Exited lets the conversation forget that id
        string? resumed = provider == "claude" ? ResumeFor(t, provider, account.Id) : null;
        bool begun = false;
        var events = new ChatEventPump(ui);
        string last = s.Model; // T3's word on the model may move it on; the chat may stand on a later pick already
        if (s is T3Session t3)
        {
            t3.BeforeSend += page => events.Post(() =>
            {
                if (Current() is not null && T3History.Append(t, page, t.Messages.Count - 2)) Updated?.Invoke(t);
            });
            t3.TextReplaced += text => events.Post(() =>
            {
                if (Current() is not { } m) return;
                if (leads.ContainsKey(t.Id)) leads[t.Id] = new ChatTitles.Lead();
                m.Text = Shown(t, text);
                m.Status = null;
                Updated?.Invoke(t);
            });
            ChatMessage? worked = null;
            t3.Worked += reply => events.Post(() =>
            {
                if (Current() is not { } m) return;
                worked = m;
                m.Work = reply.Work;
                m.Tools = reply.Done;
                Updated?.Invoke(t);
            });
            t3.Changed += files => events.Post(() =>
            {
                if (!IsCurrent() || worked?.Work is not { } work) return;
                worked.Work = work with { Changed = files };
                Updated?.Invoke(t);
            });
            t3.ModelConfirmed += model => events.Post(() =>
            {
                if (!IsCurrent() || t.Model != last || t.T3Options is not null && !ReferenceEquals(t.T3Options, t3.Choices)) return;
                if (t.Model != model) t.T3Observed = null;
                else if (t3.Applied is not null) t.T3Observed = t3.Applied;
                t.T3Options = null;
                t.T3ModelPicked = false;
                t.Model = last = model;
            });
        }
        s.SessionStarted += id => events.Post(() =>
        {
            begun = true;
            if (!IsCurrent()) return;
            if (warm.TryGetValue(t.Id, out var waiting) && ReferenceEquals(waiting.Session, s))
            {
                waiting.InitId = id; // nothing has been sent: the conversation keeps its own id until a turn happens
                return;
            }
            if (provider != "t3" || t.SessionId != id) t.T3LastReply = null;
            if (provider != "t3") t.T3ProjectKey = null;
            else if (s is T3Session launched && t.SessionId is null)
            {
                // a model or options picked while the thread was being made are its next message's
                if (t.Model != last || !ReferenceEquals(t.T3Options, launched.Choices)) t.T3ModelPicked = true;
                else
                {
                    t.T3Observed = launched.Applied;
                    t.T3Options = null;
                }
            }
            t.SessionId = id;
            t.SessionProvider = provider;
            t.SessionAccount = account.Id;
            t.SessionInFolder = s is ClaudeSession { InFolder: true };
            Save(t);
        });
        void Append(string d)
        {
            if (Current() is not { } m) return;
            d = Shown(t, d);
            if (d.Length == 0) return;
            if (needBreak && m.Text.Length > 0 && !m.Text.EndsWith('\n')) m.Text += "\n\n";
            needBreak = false;
            m.Text += d;
            m.Status = null;
            Updated?.Invoke(t);
        }
        s.TextDelta += d => events.PostText(d, Append);
        s.AssistantText += whole => events.Post(() =>
        {
            if (Current() is not { } m) return;
            whole = Shown(t, whole);
            if (whole.Length == 0) return;
            if (m.Text.Length > 0 && !m.Text.EndsWith('\n')) m.Text += "\n\n";
            m.Text += whole;
            Updated?.Invoke(t);
        });
        s.Status += st => events.Post(() =>
        {
            if (Current() is not { } m) return;
            if (st is not null && s is not T3Session) needBreak = true; // T3Mirror already separates text between tool calls
            m.Status = st;
            Updated?.Invoke(t);
        });
        s.TurnEnded += (ok, err) => events.Post(() =>
        {
            if (Current() is not { } m) return;
            if (s is T3Session remote)
            {
                if (remote.LastReply is { } item) t.T3LastReply = item;
                t.T3WaitingFor = remote.WaitingFor;
            }
            if (ok && s is T3Session { QuickQuestion: true }) T3.WaitForQuickAnswer(t);
            Finish(t, m, ok, err);
            if (s is T3Session { EndWhenDone: true }) EndSession(t);
        });
        // omp's numbers (how full the model's memory is) and its tidying of it, as a line under the answer, kept with it
        if (s is IContextGauge gauge)
        {
            ChatMessage? tidying = null;
            gauge.UsageChanged += () => events.Post(() =>
            {
                if (!IsCurrent()) return;
                if (gauge.Usage is { } u) usages[t.Id] = u;
                if (gauge.Compacting) compacting.Add(t.Id);
                else compacting.Remove(t.Id);
                UsageChanged?.Invoke(t);
            });
            gauge.CompactNote += (text, running) => events.Post(() =>
            {
                // A queued note must not save the conversation again after it has been deleted.
                if (!IsCurrent()) return;
                // The final count can arrive with another answer already in progress.
                var m = (running ? null : tidying) ?? Current() ?? t.Messages.LastOrDefault(x => x.Role == "assistant");
                tidying = running ? m : null;
                if (m is null) return;
                if (running)
                {
                    if (!m.Streaming) return;
                    m.Status = text;
                }
                else
                {
                    if (m.Streaming) m.Status = null;
                    (m.Done ??= new()).Add("ℹ " + text);
                    Save(t);
                }
                Updated?.Invoke(t);
            });
        }
        s.ToolAsked += raw => events.Post(() => Asked(t, Current(), s, raw));
        s.ToolAskWithdrawn += id => events.Post(() =>
        {
            if (Current() is { } m && m.Asks.RemoveAll(a => a.RequestId == id) > 0) Updated?.Invoke(t);
        });
        // an API answer's tool calls, kept with it before it finishes (TurnEnded comes after) so the chat's file has them
        if (s is ApiSession apiSession)
        {
            apiSession.StepsDone += steps => events.Post(() =>
            {
                if (Current() is { } m) m.Steps = steps;
            });
            apiSession.Counted += tokens => events.Post(() =>
            {
                if (Current() is { } m) m.Tokens = tokens;
            });
            // a note about its tools (an MCP server left out) as a line under the answer, kept with it
            apiSession.Noted += note => events.Post(() =>
            {
                if (Current() is not { } m) return;
                (m.Done ??= new()).Add("ℹ " + note);
                Updated?.Invoke(t);
            });
        }
        s.Exited += _ => events.Post(() =>
        {
            // a process that ends mid-tidy says no more about it (omp clears its own flag without a UsageChanged): the
            // conversation is no longer tidying, and its gauge is told. Also when it was ended on purpose (세션 종료, idle,
            // EndAll take it out first); only a newer session the thread already has keeps its own flag
            if ((!sessions.TryGetValue(t.Id, out var taken) || ReferenceEquals(taken, s)) && compacting.Remove(t.Id)) UsageChanged?.Invoke(t);
            // ended on its own (not taken out first) before its id came back: the next message starts a new session, given
            // the conversation so far, rather than the same failing resume (a pre-started one too)
            if (resumed is not null && !begun && IsCurrent() && t.SessionId == resumed)
            {
                t.ForgetSession();
                Save(t);
            }
            // a pre-started process that ended on its own (its sign-in changed) is dropped as any: it counts until it is gone
            if (warm.TryGetValue(t.Id, out var idleOne) && ReferenceEquals(idleOne.Session, s))
            {
                DropWarm(t.Id);
                return;
            }
            if (sessions.TryGetValue(t.Id, out var cur) && ReferenceEquals(cur, s) && sessions.Remove(t.Id))
            {
                s.Dispose(); // one that ended on its own: what it kept (its MCP config file, the process handle) goes now
                SessionsChanged?.Invoke();
            }
        });
    }
}
