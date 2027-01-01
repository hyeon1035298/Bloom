using System.Collections.Generic;

namespace Bloom.Ai;

/// What went on for an answer of a T3 thread beside its words: how many files were read, commands run, edits made and
/// other tools used, the command running now, the files the turn changed, and what an approval is asked for.
internal sealed record AnswerWork
{
    public int Read { get; init; }
    public int Ran { get; init; }
    public int Edits { get; init; }
    public int Others { get; init; }
    public RunningCommand? Running { get; init; }
    public ChangedFiles? Changed { get; init; }

    /// The command (or what else) that waits for the user's yes in T3; null when T3 does not say.
    public string? Asked { get; init; }

    /// What waits for the yes (Asked) is known to be a command, not a change to a file or another tool.
    public bool AsksCommand { get; init; }

    /// "파일 6개 읽음, 명령 2개 실행"; empty when nothing was used yet.
    public string Words
    {
        get
        {
            var parts = new List<string>();
            if (Read > 0) parts.Add(Tr($"파일 {Read}개 읽음", $"{Read} file(s) read"));
            if (Ran > 0) parts.Add(Tr($"명령 {Ran}개 실행", $"{Ran} command(s) run"));
            if (Edits > 0) parts.Add(Tr($"파일 {Edits}번 고침", $"{Edits} edit(s)"));
            if (Others > 0) parts.Add(Tr($"도구 {Others}번 사용", $"{Others} tool use(s)"));
            return string.Join(", ", parts);
        }
    }
}
