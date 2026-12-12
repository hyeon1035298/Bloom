using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// An event an action sends to the host (spec/language.md, section 6.3): its type (`continue_conversation`,
/// `open_url`, or a custom action's name), the message for the conversation, its params, the form it was triggered
/// in, and the form state that goes with it (the named form as `{ name: fields }`, or the whole state outside a form).
internal sealed record OpenUiEvent(string Type, string HumanFriendlyMessage, JsonObject Params, string? FormName, JsonObject FormState)
{
    public const string ContinueConversation = "continue_conversation";
    public const string OpenUrl = "open_url";

    /// The event as the host's JSON: `{ type, params, humanFriendlyMessage, formState, formName? }`.
    public JsonObject ToJson()
    {
        var json = new JsonObject
        {
            ["type"] = Type,
            ["params"] = Params.DeepClone(),
            ["humanFriendlyMessage"] = HumanFriendlyMessage,
            ["formState"] = FormState.DeepClone(),
        };
        if (FormName is not null) json["formName"] = FormName;
        return json;
    }
}
