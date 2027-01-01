using System;

namespace Bloom.Ai;

/// What one stream event said: answer text, that the stream is over (`Done`: nothing more to read), the provider's
/// error message, whether the answer ended whole or cut short (`End`), pieces of tool calls (`Calls`), a piece of the
/// model's reasoning as text (`Reasoning`: DeepSeek's reasoning_content) and a whole reasoning item (`Thought`: a
/// Responses one, its JSON) and the call's token counts so far (`Tokens`, from its usage fields).
internal readonly record struct ApiChunk(string? Text = null, bool Done = false, string? Error = null, ApiEnd End = ApiEnd.None, ApiCallPiece[]? Calls = null,
    string? Reasoning = null, string? Thought = null, ApiTokens? Tokens = null)
{
    public static ApiChunk None => default;

    /// Ignore non-JSON chatter, but a broken JSON event may have contained part of a tool's arguments.
    /// Even a later completion must not let that call run.
    public static ApiChunk Unreadable(SseEvent e) =>
        e.Data.AsSpan().TrimStart() is ['{', ..] || e.Name is "content_block_start" or "content_block_delta"
            or "response.output_item.added" or "response.output_item.done" or "response.function_call_arguments.delta"
            ? new ApiChunk(Done: true, End: ApiEnd.Cut) : None;

    /// The stream's last event, the answer whole.
    public static readonly ApiChunk Finished = new(Done: true, End: ApiEnd.Complete);
}
