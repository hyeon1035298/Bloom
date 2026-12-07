using System;
using System.Text;

namespace Bloom.Lab;

/// A step of an experiment's run while it goes on (LabChat.Begin): the AI's thinking and text as their pieces come (from
/// any thread), a status line where no text comes (ChatGPT, omp, work done here), and its end, which keeps it in the
/// chat's file. The pieces stay in memory until the end; 실험 채팅 reads them with Read and shows them live.
internal sealed class LabStep
{
    /// Text past this many characters is not kept (an API answer stops at ApiLimits.MaxAnswerText too).
    public const int MaxText = 1_000_000;

    private readonly LabChat chat;
    private readonly object gate = new();
    private readonly StringBuilder thinking = new(), text = new();
    private string? status;
    private DateTime? lastOutput;
    private int version;

    internal LabStep(LabChat chat, LabChatEntry entry)
    {
        this.chat = chat;
        Entry = entry;
    }

    /// The step's entry; its End, Took, Thinking and Text are set when it ends.
    public LabChatEntry Entry { get; }

    public bool Ended => Entry.End is not null;

    /// The status words of the AI thinking, writing, and using a tool.
    public static string ThinkingNow => Tr("생각 중", "Thinking");

    public static string WritingNow => Tr("쓰는 중", "Writing");

    public static string UsingTools => Tr("도구 사용 중", "Using tools");

    /// A piece of what the AI thinks (an empty one: it has begun to think).
    public void Thinking(string piece) => Add(thinking, piece, ThinkingNow);

    /// A piece of what the AI writes (an empty one: it has begun to write).
    public void Text(string piece) => Add(text, piece, WritingNow);

    /// What is going on where no text shows it ("도구 사용").
    public void Status(string words)
    {
        lock (gate)
        {
            status = words;
            lastOutput = DateTime.UtcNow;
            version++;
        }
    }

    private void Add(StringBuilder into, string piece, string words)
    {
        lock (gate)
        {
            if (into.Length + piece.Length <= MaxText) into.Append(piece);
            status = words;
            lastOutput = DateTime.UtcNow;
            version++;
        }
    }

    /// The step as it stands, past what is already shown (`thinkingShown`, `textShown` characters of each): the thinking
    /// and text after those, its status, when output last came (null: none yet) and a number that changes with every
    /// piece.
    public LabStepState Read(int thinkingShown, int textShown)
    {
        lock (gate) return new LabStepState(After(thinking, thinkingShown), After(text, textShown), status, lastOutput, version);
    }

    private static string After(StringBuilder sb, int shown) => shown < sb.Length ? sb.ToString(shown, sb.Length - shown) : "";

    /// The step ends (`end` LabStatus.Done, Failed or Stopped) and is kept: `error` why it failed, `note` its short
    /// result, `answer` its text when none came in pieces (an answer given at once). A second end is ignored.
    public void End(string end, string? error = null, string? note = null, string? answer = null)
    {
        lock (gate)
        {
            if (Entry.End is not null) return;
            Entry.Thinking = thinking.Length > 0 ? thinking.ToString() : null;
            Entry.Text = text.Length > 0 ? text.ToString() : answer ?? "";
            Entry.Took = Math.Round((DateTime.UtcNow - Entry.At).TotalSeconds, 1);
            Entry.Error = error;
            Entry.Note = note;
            Entry.End = end;
            version++;
        }
        chat.Ended(this);
    }
}
