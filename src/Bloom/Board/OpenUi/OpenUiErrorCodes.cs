namespace Bloom.Board.OpenUi;

/// The error codes of OpenUI Lang (spec/language.md, section 8.2), plus the two limit codes Bloom adds. The codes cross
/// the wire unchanged, so whoever wrote the card reads the same words the spec uses.
internal static class OpenUiErrorCodes
{
    public const string UnknownComponent = "unknown-component";
    public const string MissingRequired = "missing-required";
    public const string NullRequired = "null-required";
    public const string TypeMismatch = "type-mismatch";
    public const string ExcessArgs = "excess-args";
    public const string InlineReserved = "inline-reserved";
    public const string UnknownFunction = "unknown-function";
    public const string QueryCycle = "query-cycle";
    public const string NoRoot = "no-root";
    public const string ParseFailed = "parse-failed";
    public const string ParseException = "parse-exception";
    public const string RuntimeError = "runtime-error";
    public const string RenderError = "render-error";
    public const string ToolNotFound = "tool-not-found";
    public const string ToolError = "tool-error";

    /// A program, a string, a state or an evaluation went past a size or count in OpenUiLimits.
    public const string SizeLimit = "size-limit";

    /// Brackets, expressions or nested references went deeper than OpenUiLimits allows.
    public const string DepthLimit = "depth-limit";

    // Where an error came from (the error object's `source`).
    public const string SourceParser = "parser";
    public const string SourceRuntime = "runtime";
    public const string SourceQuery = "query";
    public const string SourceMutation = "mutation";

    /// The severity of an error the page renders through (today only the non-fatal no-root).
    public const string SeverityWarning = "warning";
}
