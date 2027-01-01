using System;
using System.Buffers;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ai;

/// What the lines of one pi or omp session file say: whose session it is, and the turn it is in. A turn runs from the
/// person's message to the answer that asks for no more tools. Times are UTC.
internal sealed class PiSession(string tool)
{
    // An answer that failed is asked for again after a wait of up to a minute; nothing is written when that is given up.
    private static readonly TimeSpan Quiet = TimeSpan.FromMinutes(30), RetryQuiet = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan Ahead = TimeSpan.FromMinutes(1); // a time further in the future is no time

    private const int LongestId = 256, OpeningMost = 4096;
    private static readonly SearchValues<char> IdLetters = SearchValues.Create("ABCDEFGHIJKLMNOPQRSTUVWXYZabcdefghijklmnopqrstuvwxyz0123456789._-");

    private readonly List<(string Call, string Tool)> waits = []; // the calls that wait for the person, first asked first
    private DateTime created, began;
    private bool forked, retrying, spoken;
    private string? name, opening; // the session's name as written, and the person's first message to compare it with
    private string? failed; // the failed answer that ended the turn: work after it goes on with the same turn

    public string? Id { get; private set; }
    public string? Title { get; private set; }
    public string? ContinuationOf { get; private set; } // the session whose lines, and running turn, moved here
    public bool TitleSlot { get; private set; } // omp: the first line is the title, written over in place
    public bool Skip { get; private set; } // no session, Bloom's own run or a subagent's: never news
    public bool Cut { get; private set; } // lines were left out, and the ones since haven't told yet whether a turn is open
    public bool TurnOpen { get; private set; }
    public DateTime Since { get; private set; } // the person's last message, where a run card starts its turn too
    public DateTime LastEvent { get; private set; }

    public bool Working(DateTime now) => TurnOpen && now - LastEvent < (retrying ? RetryQuiet : Quiet);

    /// A title is kept in the notice history, so it holds no words of the conversation (Named): the tool's name stands in.
    public AgentTask Task() => new(tool + ":" + Id, tool, Title ?? tool, null, waits.Count > 0, Since.ToLocalTime(),
        Wants: waits.Count > 0 ? WaitWords.OfClaude(waits[0].Tool, default) : null);

    /// Takes one line in. Not null when it completed the turn: how long that took.
    public TimeSpan? Step(in PiEntry e, DateTime now)
    {
        switch (e.Type)
        {
            case "title":
                TitleSlot = true;
                Named(e.Source == "user" ? e.Title : null); // else omp made it out of the conversation
                return null;
            case "session":
                Header(e);
                return null;
        }
        Skip |= Id is null || e.Type == "session_init"; // the header comes first; only a subagent's file holds its task
        if (Skip) return null;
        if (e.Type == "session_info" && tool == PiFolder.Pi) Named(e.Name);
        if (!spoken && e.Role == "user" && !Own(e))
        {
            spoken = true;
            if (e.Opening is { } text)
                opening = string.Join(' ', text[..Math.Min(text.Length, OpeningMost)].Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            Named(name);
        }
        // A fork starts with the lines of the session it came from, their times unchanged: that work isn't its own.
        if (e.At == default || e.At > now + Ahead || forked && e.At < created) return null;
        switch (e.Type)
        {
            case "session_end" or "session_close" or "session_shutdown":
                Close();
                return null;
            case "message":
                return Message(e);
            case "context_edit" when failed is not null && e.Dropped && e.TargetId == failed: // pi asks again
                failed = null;
                TurnOpen = retrying = true;
                Seen(e.At);
                return null;
            case "custom" when tool == PiFolder.Omp:
                Note(e);
                return null;
        }
        return null;
    }

    /// The turn moved to another file, or the process behind it is gone: over without a completion.
    public void Close()
    {
        TurnOpen = retrying = Cut = false;
        failed = null;
        waits.Clear();
    }

    /// The lines from here to the next ones given weren't read: what they did to the turn isn't known.
    public void Gap()
    {
        Close();
        Cut = spoken = true;
    }

    private void Header(in PiEntry e)
    {
        if (e.Id is not { Length: > 0 and <= LongestId } || e.Id.AsSpan().ContainsAnyExcept(IdLetters) || Id is not null && Id != e.Id)
        {
            Skip = true;
            return;
        }
        Id = e.Id;
        created = e.At;
        ContinuationOf = e.ContinuationOf;
        forked = e.ParentSession is not null && ContinuationOf is null;
        if (!TitleSlot && e.TitleSource == "user") Named(e.Title);
        Skip |= e.ParentSessionId is not null || e.Source == "subagent" || AgentText.IsBloomRun(e.Cwd);
    }

    private TimeSpan? Message(in PiEntry e)
    {
        if (e.Role == "user")
        {
            Skip |= e.Attribution == "subagent";
            Cut = false;
            if (!TurnOpen && Own(e)) return null;
            Seen(e.At);
            if (!TurnOpen) began = e.At;
            Close();
            TurnOpen = true;
            Since = e.At;
            return null;
        }
        bool answer = e.Role == "assistant";
        if (!answer && e.Role != "toolResult") return null;
        if (!TurnOpen)
        {
            if (Cut) Since = began = e.At; // it began before the part that was read
            else if (failed is null) return null;
            TurnOpen = true;
        }
        Cut = retrying = false;
        failed = null;
        Seen(e.At);
        if (!answer)
        {
            Answered(e.Call);
            return null;
        }
        switch (e.StopReason)
        {
            case "aborted" or "cancelled":
                Close();
                return null;
            case "error" or "failed":
            case "length" when e.Calls is null:
                Close();
                failed = e.Id ?? "";
                return null;
            case "stop" or "endTurn" when e.Calls is null:
                Close();
                // The lines a continued session took over were news in the file they came from.
                return e.At < created ? null : e.At > began ? e.At - began : TimeSpan.Zero;
        }
        foreach (var (call, asked) in e.Calls ?? [])
            if (asked is "ask" or "ask_user" or "request_user_input" or "request_user_input_async") waits.Add((call, "AskUserQuestion"));
        return null;
    }

    /// omp's notes beside the conversation. Only the name of the tool is kept of a request: its reason can hold a command.
    private void Note(in PiEntry e)
    {
        switch (e.CustomType)
        {
            case "tool_approval_requested" when TurnOpen:
                waits.Add((e.Call ?? "", e.Tool ?? ""));
                Seen(e.At);
                break;
            case "tool_approval_resolved":
                Answered(e.Call);
                if (TurnOpen) Seen(e.At);
                break;
            case "session_exit" or "session_activation": // the process ended, or another one opened the session
                Close();
                break;
        }
    }

    private void Answered(string? call) => waits.RemoveAll(w => w.Call == (call ?? ""));

    private void Seen(DateTime at)
    {
        if (at > LastEvent) LastEvent = at;
    }

    /// What omp says to itself, or to a subagent.
    private static bool Own(in PiEntry e) => e.Synthetic || e.Attribution == "agent";

    /// T3 Code names pi's sessions after the person's first message, cut short: a name that is cut, says mostly what that
    /// message says or can't be compared with it is no title.
    private void Named(string? given)
    {
        name = given;
        Title = null;
        if (opening is null || AgentText.Title(name) is not { } title || title.EndsWith("...", StringComparison.Ordinal) || title.EndsWith('…')) return;
        var words = title.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        // A prefix can outnumber the copied words, and not every language separates words with spaces.
        if (string.Join(' ', words).Contains(opening, StringComparison.OrdinalIgnoreCase)) return;
        int said = words.Count(w => opening.Contains(w, StringComparison.OrdinalIgnoreCase));
        if (said * 2 < words.Length) Title = TokenSessionInfo.Clean(title);
    }
}
