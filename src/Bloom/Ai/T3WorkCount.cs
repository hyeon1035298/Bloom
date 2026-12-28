using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ai;

/// What one answer of a T3 thread took beside its words, summed up from its items in the order they stand (T3Mirror).
internal sealed class T3WorkCount
{
    /// The kinds of item that are counted by themselves; every other tool call is one of the others.
    internal const string Command = "command_execution", Edit = "file_change", Checkpoint = "checkpoint", Approval = "approval_request", Question = "user_input_request";

    private readonly HashSet<string> read = new(StringComparer.Ordinal); // a file read again is still one file
    private int ran, edits, others;
    private readonly List<T3Item> open = new(); // the commands that run, the last begun at the end
    private readonly Dictionary<string, DateTime?> allowed = new(StringComparer.Ordinal); // when the user said yes to one, by its id
    private bool waits, asksCommand;
    private string? asked;
    private ChangedFiles? changed;

    /// `line`: what the chat calls the tool (T3Mirror.ToolLine).
    public void Take(T3Item item, string line)
    {
        switch (item.Type)
        {
            case Checkpoint:
                changed = item.Changed;
                break;
            case Question:
                break;
            case Approval:
                var command = AskedFor(item);
                if (!item.Done) (waits, asked, asksCommand) = (true, command?.Command ?? item.Command, command is not null || item.Command?.Contains(Folder, StringComparison.Ordinal) == true);
                else if (command is not null) allowed[command.Id] = item.Updated;
                break;
            case Command when !item.Done:
                open.Add(item);
                break;
            case Command:
                ran++;
                break;
            case Edit:
                if (item.Done) edits++;
                break;
            default:
                if (!item.Done) break;
                if (Reads(line)) read.Add(line);
                else others++;
                break;
        }
    }

    /// The sum; null when nothing went on. `running`: the turn still goes, so a command left open is one that runs.
    public AnswerWork? Of(bool running)
    {
        var work = new AnswerWork
        {
            Read = read.Count,
            Ran = ran,
            Edits = edits,
            Others = others,
            Changed = changed,
            Asked = running ? asked : null,
            AsksCommand = running && asksCommand,
            Running = running && !waits && open is [.., { Command: { } line } now] ? new RunningCommand(now.Id, line, Began(now)) : null,
        };
        return work == None ? null : work;
    }

    private static readonly AnswerWork None = new();

    /// How the line begins that names the folder a command would run in: only an approval of a command has one, so it is
    /// known for one even where the command itself is not among the running ones.
    private const string Folder = "\ncwd ";

    /// The running command an approval is asked for. T3 ties the two by nothing but the words: an approval says the whole
    /// command first (then its folder, a reason), or only that it is for a command, which is the last one begun. Null for
    /// an approval of anything else.
    private T3Item? AskedFor(T3Item approval) => approval.Command is { } words
        ? open.FindLast(c => c.Command is { } line && words.StartsWith(line, StringComparison.Ordinal) && (words.Length == line.Length || words[line.Length] == '\n'))
        : approval.Text is "command" or "" ? open.LastOrDefault() : null;

    /// It ran from when T3 wrote it, or from the user's yes where one was asked for.
    private DateTime? Began(T3Item command) => command.Updated is { } at && allowed.GetValueOrDefault(command.Id) is { } yes && yes > at ? yes : command.Updated;

    private static bool Reads(string line) =>
        line.StartsWith("Read", StringComparison.OrdinalIgnoreCase) && (line.Length == 4 || !char.IsLetter(line[4])) || line.EndsWith("읽음", StringComparison.Ordinal);
}
