using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Ai;

/// One reader per thread: the conversation in the chat window and a quick question an add-on can answer.
/// An active Bloom send owns its own reader until the turn ends.
internal sealed partial class T3Chats
{
    private ChatThread? owner;
    private ChatThread? quickQuestion;
    private readonly Dictionary<ChatThread, T3Feed?> readers = new();
    public Action<ChatThread>? SaveOwned { get; init; }

    public void SelectOwner(ChatThread chat)
    {
        owner = chat.T3 is null && AiModels.IsT3(chat.Model) ? chat : null;
    }

    public void ForgetOwner(ChatThread chat)
    {
        if (owner != chat && quickQuestion != chat) return;
        if (owner == chat) owner = null;
        if (quickQuestion == chat) quickQuestion = null;
        WatchFeed();
    }

    /// The launcher has no chat window to watch a question while the user answers it from elsewhere.
    /// Complete() will start the read as soon as the active turn releases it.
    public void WaitForQuickAnswer(ChatThread chat) => quickQuestion = chat;

    public void OwnerChanged(ChatThread chat)
    {
        if (owner != chat && quickQuestion != chat) return;
        if (quickQuestion == chat && chat.Busy) quickQuestion = null; // answering from Bloom itself
        WatchFeed();
    }

    private ChatThread? Ready(ChatThread? chat) =>
        !shutdown && T3Session.On && chat is { Busy: false, SessionProvider: "t3", SessionId: not null } t && AiModels.IsT3(t.Model) ? t : null;

    private ChatThread? Source => !shutdown && visible && Settings.Current.T3Link ? followed ?? Ready(owner) : null;
    private bool Watching(ChatThread chat) => Source == chat || Ready(quickQuestion) == chat;

    private void WatchFeed()
    {
        var source = Source;
        var pending = Ready(quickQuestion);
        foreach (var chat in readers.Keys.ToArray())
        {
            if (chat == source || chat == pending) continue;
            if (readers.Remove(chat, out var old)) old?.Dispose();
        }
        StartReader(source);
        if (pending != source) StartReader(pending);
    }

    private void StartReader(ChatThread? source)
    {
        if (source is null || readers.ContainsKey(source) || !Link.Present) return;
        string id = (source.T3?.ThreadId ?? source.SessionId)!;
        var feed = readers[source] = Link.Follow(id, settledOnly: source.T3 is null);
        if (feed is not null) _ = Listen(feed, source, id);
        else if (source.T3 is null) _ = CatchUp(source, id);
    }

    private async Task Listen(T3Feed feed, ChatThread chat, string id)
    {
        var ct = life.Token;
        // Reopening a saved chat must not wait for the stream to sign in. A slow first snapshot gets
        // one normal read, not a new polling loop for every idle chat.
        bool owned = chat.T3 is null;
        var wait = owned ? T3Session.PollEvery : Timeout.InfiniteTimeSpan;
        try
        {
            while (await feed.Next(wait, ct).ConfigureAwait(false) is { } batch)
            {
                wait = Timeout.InfiniteTimeSpan;
                if (owned)
                {
                    // Let the feed coalesce the next refresh while reading. A concurrent read would
                    // be refused as busy, losing the only notification of a completed add-on turn.
                    await ui.InvokeAsync(() => readers.GetValueOrDefault(chat) == feed ? CatchUp(chat, id) : Task.CompletedTask,
                        System.Windows.Threading.DispatcherPriority.Background, ct).Task.Unwrap().ConfigureAwait(false);
                    continue;
                }
                await ui.InvokeAsync(() =>
                {
                    if (readers.GetValueOrDefault(chat) != feed || Source != chat) return;
                    if (mirrors.TryGetValue(id, out var mirror) && mirror.TryAppend(batch))
                    {
                        var last = chat.Messages.LastOrDefault();
                        Render(chat, last?.Question, last?.ApprovalWait == true);
                    }
                    else _ = Tick();
                }, System.Windows.Threading.DispatcherPriority.Background, ct);
            }
            await ui.InvokeAsync(() =>
            {
                if (readers.GetValueOrDefault(chat) != feed) return;
                readers.Remove(chat);
                feed.Dispose();
                if (!Watching(chat)) return;
                if (chat.T3 is null) _ = CatchUp(chat, id);
                else _ = Tick(); // the next schedule uses the original polling interval
            }, System.Windows.Threading.DispatcherPriority.Background, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested || ui.HasShutdownStarted) { }
    }

    private async Task CatchUp(ChatThread chat, string id)
    {
        if (!Watching(chat) || !Link.Present || chat.SessionId != id || !Owned(id)) return;
        var got = await T3Read.Page(Link, "t3owner:" + id, T3History.ReadArgs(id), life.Token, chat.T3LastReply);
        if (!Watching(chat) || chat.SessionId != id || !Owned(id)) return;
        if (got.Why == "t3-off") Connection(false);
        if (got.Page is not { } page) return;
        if (page.Thread is not { } row || row.Id != id) return;
        Connection(true);
        bool changed = T3History.Append(chat, page, chat.Messages.Count);
        if (changed && row.Pending == 0) chat.T3WaitingFor = null; // an answer from another surface is now in the chat
        if (quickQuestion == chat && changed)
        {
            quickQuestion = null;
            WatchFeed(); // release only the question reader, unless the same chat is still in the window
        }
        if (chat.T3ProjectKey != (row.ProjectId ?? ScratchKey))
        {
            chat.T3ProjectKey = row.ProjectId ?? ScratchKey;
            changed = true;
        }
        if (!chat.T3ModelPicked && row.Instance.Length > 0 && row.Model.Length > 0)
        {
            string model = AiModels.T3(row.Instance, row.Model);
            if (model != chat.Model)
            {
                chat.Model = model;
                chat.T3Observed = chat.T3Options = null;
                changed = true;
            }
        }
        if (!changed) return;
        SaveOwned?.Invoke(chat);
        updated(chat);
    }
}
