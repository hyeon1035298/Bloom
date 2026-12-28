using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;
using System.Threading.Tasks;

namespace Bloom.Ai;

/// What was said last in a listed thread, for the cards of a new chat's page (ResumeCard): the question it waits on, else
/// the end of its last message. A thread the window has not opened is read for it once, and again only after the list has
/// told that the thread changed; nothing asks T3 on a timer, and nothing of it is kept on disk.
internal sealed partial class T3Chats
{
    /// The newest messages asked for: the last can be one with no words yet.
    private const int SaidMessages = 4;

    /// A thread that could not be read is asked for again no sooner than this.
    private static readonly TimeSpan SaidAgain = TimeSpan.FromMinutes(1);

    /// The thread as the list had it when it was read. `Failed`: when it could not be; the words are the ones before then.
    private sealed record Said(DateTime Updated, bool Waits, bool Active, string? Words, DateTime? Failed = null)
    {
        public bool Of(T3Row row) => Updated == row.Updated && Waits == row.Waits && Active == row.Active;
    }

    private readonly Dictionary<string, Said> said = new(); // by T3's thread id
    private readonly HashSet<string> askingSaid = new();

    /// What was said in it last, as far as it is known here; null while it is not. Words read for a card since the thread was
    /// last opened are newer than those its chat has (Chat).
    internal string? LastWords(T3Row row) => said.GetValueOrDefault(row.Id)?.Words ?? (Opened(row.Id) is { } open ? ResumeChats.LastWords(open) : null);

    /// The thread read for its last words where they are not known as the list has it now; true once it was asked for. The
    /// list may have moved on by then: a card looks again.
    internal async Task<bool> ReadLastWords(T3Row row)
    {
        if (shutdown || !Link.Present) return false;
        var before = said.GetValueOrDefault(row.Id);
        if (before is not null && before.Of(row) && (before.Failed is not { } at || DateTime.UtcNow - at < SaidAgain)) return false;
        if (!askingSaid.Add(row.Id)) return false;
        try
        {
            var (words, read) = await AskLastWords(row);
            if (shutdown) return false;
            said[row.Id] = read ? new(row.Updated, row.Waits, row.Active, words) : new(row.Updated, row.Waits, row.Active, before?.Words, DateTime.UtcNow);
        }
        finally
        {
            askingSaid.Remove(row.Id);
        }
        return true;
    }

    private async Task<(string? Words, bool Read)> AskLastWords(T3Row row)
    {
        // an Antigravity thread's question is not Bloom's to ask for, and a yes it waits for comes with no question
        if (row.Waits && !T3Threads.AntigravityInstance(row.Instance) && await ReadQuestion(Link, row.Id, life.Token) is { } question)
            return (ResumeChats.WordsOf(question), true);
        var args = new JsonObject { ["threadId"] = row.Id, ["view"] = "messages", ["limit"] = SaidMessages, ["maxCharsPerItem"] = MaxChars, ["runLimit"] = 1 };
        var got = await Link.Look("said:" + row.Id, "t3_thread_read", args, life.Token);
        return got.Node is { } node ? (ResumeChats.LastWords(T3Wire.Read(node).Items), true) : (null, false);
    }
}
