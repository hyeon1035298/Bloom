using System;
using System.Collections.Generic;

namespace Bloom.Lab;

/// One entry of an experiment's 실험 채팅 (LabChat), one line of its chat.jsonl: a mark between steps (반복 회차, 다시
/// 하기), a step of the run (an AI's answer with what it thought and wrote, or work done here such as 측정), the words
/// the user sent from the composer, or the screen's short reply to them.
internal sealed class LabChatEntry
{
    public const string MarkKind = "mark", StepKind = "step", UserKind = "user", ReplyKind = "reply";

    public string Kind { get; set; } = "";

    /// When it was added (a step: when it started), UTC.
    public DateTime At { get; set; }

    /// A mark's or a reply's words, the user's words, a step's written text.
    public string Text { get; set; } = "";

    /// A step's name ("쓰기").
    public string? Name { get; set; }

    /// The model and level a step asked (none for work done here).
    public string? Model { get; set; }

    public string? Effort { get; set; }

    /// What a step's AI thought, where it shows that.
    public string? Thinking { get; set; }

    /// How a step ended (LabStatus.Done, Failed or Stopped); null while it runs.
    public string? End { get; set; }

    /// How long a step took, in seconds.
    public double Took { get; set; }

    /// A step's short result line ("고칠 곳 3개").
    public string? Note { get; set; }

    /// Why a step failed; a reply that says something failed.
    public string? Error { get; set; }

    /// The names of the files the user sent.
    public List<string>? Files { get; set; }
}
