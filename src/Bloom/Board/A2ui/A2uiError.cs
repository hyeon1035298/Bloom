using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// One error in the protocol's shape: a code, a sentence, and where it happened (the surface, and a JSON Pointer into
/// the messages the agent sent, such as /0/updateComponents/components/2/text).
internal sealed record A2uiError(A2uiErrorKind Kind, string Message, string? SurfaceId = null, string? Path = null, string? FunctionCallId = null)
{
    /// The protocol's error code for this error.
    public string Code => Kind switch
    {
        A2uiErrorKind.Integrity => "INTEGRITY_ERROR",
        A2uiErrorKind.Recursion => "RECURSION_LIMIT_EXCEEDED",
        A2uiErrorKind.Catalog => "CATALOG_NOT_FOUND",
        A2uiErrorKind.Expression => "EXPRESSION_ERROR",
        A2uiErrorKind.Execution => "EXECUTION_ERROR",
        A2uiErrorKind.InvalidAction => "INVALID_ACTION",
        A2uiErrorKind.InvalidFunctionCall => "INVALID_FUNCTION_CALL",
        _ => "VALIDATION_FAILED",
    };

    /// The error object: code, message, and surfaceId, path or functionCallId when known.
    public JsonObject ToJson()
    {
        var error = new JsonObject { ["code"] = Code, ["message"] = Message };
        if (FunctionCallId is not null) error["functionCallId"] = FunctionCallId;
        else if (SurfaceId is not null) error["surfaceId"] = SurfaceId;
        if (Path is not null) error["path"] = Path;
        return error;
    }

    /// The renderer-to-agent `error` message that carries it.
    public JsonObject ToMessage() => new() { ["version"] = A2uiLimits.ProtocolVersion, ["error"] = ToJson() };

    /// The same error placed on a surface and at a path, where it has none yet.
    public A2uiError At(string? surfaceId, string? path) => this with { SurfaceId = SurfaceId ?? surfaceId, Path = Path ?? path };
}
