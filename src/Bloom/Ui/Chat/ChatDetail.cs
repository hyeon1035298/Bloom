using System.Collections.Generic;
using Bloom.Ai;

namespace Bloom.Ui;

/// The latest turn with work or files. Keep only the fields the panel shows in its comparison: T3 replaces tool
/// lists with equal lists during streaming, and the reply itself matters only once it is complete.
internal readonly record struct ChatDetail
{
    public int Index { get; private init; }
    public ChatMessage? Question { get; private init; }
    public ChatMessage? Answer { get; private init; }
    public AnswerWork? Work { get; private init; }
    public string? Status { get; private init; }
    public string? Result { get; private init; }
    public bool Streaming { get; private init; }
    public bool Failed { get; private init; }
    public bool Approval { get; private init; }
    public bool Reply { get; private init; }
    public bool Writing { get; private init; }
    public (string? First, string? Second, string? Last) Recent { get; private init; }
    private (List<string>? Files, int Count, string? Image) Attached { get; init; }
    private (List<string>? Files, int Count) Made { get; init; }

    public bool Useful => Question is not null || Answer is not null;

    public bool SameResults(ChatDetail other) => Question == other.Question && Answer == other.Answer
        && Result == other.Result && Attached == other.Attached && Made == other.Made && Work?.Changed == other.Work?.Changed;

    /// A text-only follow-up keeps the previous result in reach. A new turn, a new thread or a refresh checks the
    /// whole history; a streamed fragment only has to check this turn and the last known result.
    public static ChatDetail Latest(IReadOnlyList<ChatMessage> messages, int? previous = null)
    {
        int tail = messages.Count - 1;
        for (int i = tail; i >= 0;)
        {
            var answer = messages[i].Role == "assistant" ? messages[i] : null;
            int ask = answer is null ? i : i - 1;
            var question = ask >= 0 && messages[ask].Role == "user" ? messages[ask] : null;
            var work = answer?.Work;
            var done = answer?.Tools ?? answer?.Done;
            int count = done?.Count ?? 0;
            bool reply = answer?.Question is not null;
            bool approval = answer is { ApprovalWait: true } or { Asks.Count: > 0 };
            if (question?.Files is { Count: > 0 } || question?.Image is not null || answer?.Files is { Count: > 0 }
                || count > 0 || work is { Read: > 0 } or { Ran: > 0 } or { Edits: > 0 } or { Others: > 0 }
                    or { Running: not null } or { Changed: not null } || approval)
            {
                bool streaming = answer?.Streaming == true;
                return new ChatDetail
                {
                    Index = i,
                    Answer = answer,
                    Question = question,
                    Work = work,
                    Reply = reply,
                    Approval = approval,
                    Streaming = streaming,
                    Failed = answer?.Error == true,
                    Status = streaming && !reply && !approval ? work?.Running?.Line ?? answer?.Status : null,
                    Result = answer is { Streaming: false, Error: false, Text.Length: > 0 } ? answer.Text : null,
                    Writing = streaming && answer?.Text.Length > 0,
                    Recent = (count >= 3 ? done![^3] : null, count >= 2 ? done![^2] : null, count >= 1 ? done![^1] : null),
                    Attached = (question?.Files, question?.Files?.Count ?? 0, question?.Image),
                    Made = (answer?.Files, answer?.Files?.Count ?? 0),
                };
            }
            int before = question is null ? i - 1 : ask - 1;
            i = i == tail && answer?.Streaming == true && previous is { } at && at < i ? at : before;
        }
        return default;
    }
}
