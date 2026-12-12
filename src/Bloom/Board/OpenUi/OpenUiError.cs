using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// One error in the spec's shape (spec/language.md, section 8.3), ready to paste into a model conversation: where it
/// came from, its code, the statement and component it names, a JSON Pointer to the prop, a sentence, and a hint (the
/// component's signature, or the names that exist).
internal sealed record OpenUiError(
    string Source,
    string Code,
    string Message,
    string? StatementId = null,
    string? Component = null,
    string? Path = null,
    string? Hint = null,
    string? Severity = null,
    string? ToolName = null)
{
    /// True for an error the page renders through (the fallback entry's no-root).
    public bool IsWarning => Severity == OpenUiErrorCodes.SeverityWarning;

    /// The error object, with only the fields it has.
    public JsonObject ToJson()
    {
        var error = new JsonObject { ["source"] = Source, ["code"] = Code };
        if (StatementId is not null) error["statementId"] = StatementId;
        if (Component is not null) error["component"] = Component;
        if (!string.IsNullOrEmpty(Path)) error["path"] = Path;
        error["message"] = Message;
        if (Hint is not null) error["hint"] = Hint;
        if (Severity is not null) error["severity"] = Severity;
        if (ToolName is not null) error["toolName"] = ToolName;
        return error;
    }

    /// A limit error: the whole program, state or render was refused.
    public static OpenUiError Limit(string code, string message, string? statementId = null) =>
        new(OpenUiErrorCodes.SourceParser, code, message, statementId);
}
