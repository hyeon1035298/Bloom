using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Bloom.Board.OpenUi;

/// Where checks report: the errors of one parse or one runtime check, the statement being read, and whether the
/// text is still streaming. Every error of a kind reads the same, because its message is written here and call sites
/// supply only the parts that vary.
internal sealed class OpenUiIssues
{
    private const string UnknownFunctionHint = "Available functions and actions: ";

    public OpenUiIssues(OpenUiLibrary? library, bool partial)
    {
        Library = library;
        Partial = partial;
    }

    /// The library whose component names a slot check reads; null for a runtime check of a call's arguments.
    public OpenUiLibrary? Library { get; }

    /// True while the text is still streaming: enum and object-key checks wait for the end.
    public bool Partial { get; }

    public List<OpenUiError> Errors { get; } = [];

    /// The statement the errors reported now belong to.
    public string? StatementId { get; set; }

    private void Push(string code, string component, string path, string message, string? hint = null, string? severity = null) =>
        Errors.Add(new OpenUiError(OpenUiErrorCodes.SourceParser, code, message, StatementId, component,
            path.Length > 0 ? path : null, hint, severity));

    public void TypeMismatch(string component, string path, string expected, string actual) =>
        Push(OpenUiErrorCodes.TypeMismatch, component, path, $"field \"{path}\" expects {expected} but got {actual}");

    /// missing-required or null-required; the signature is given for a prop of a component or call.
    public void MissingRequired(string component, string path, bool present, IReadOnlyList<OpenUiParam>? signature)
    {
        string hint = signature is null ? "" : " - signature: " + OpenUiLibrary.Signature(component, signature);
        Push(present ? OpenUiErrorCodes.NullRequired : OpenUiErrorCodes.MissingRequired, component, path,
            present ? $"required field \"{path}\" cannot be null{hint}" : $"missing required field \"{path}\"{hint}",
            signature is null ? null : OpenUiLibrary.SignatureHint(component, signature));
    }

    public void UnknownComponent(string component)
    {
        string available = Library is null ? "" : string.Join(", ", Library.ComponentNames);
        Push(OpenUiErrorCodes.UnknownComponent, component, "",
            $"Unknown component \"{component}\" - not found in catalog or builtins" + (available.Length > 0 ? ". Available components: " + available : ""),
            available.Length > 0 ? "Available components: " + available : null);
    }

    public void InlineReserved(string component) =>
        Push(OpenUiErrorCodes.InlineReserved, component, "",
            $"{component}() must be declared as a top-level statement, not used inline as a value",
            $"Declare as a top-level statement: myVar = {component}(...)");

    public void ExcessArgs(string component, int declared, int got) =>
        Push(OpenUiErrorCodes.ExcessArgs, component, "",
            $"{component} takes {declared.ToString(CultureInfo.InvariantCulture)} arg(s), got {got.ToString(CultureInfo.InvariantCulture)} ({(got - declared).ToString(CultureInfo.InvariantCulture)} excess dropped)");

    public void UnknownFunction(string component)
    {
        string? hint = Library is null ? null : UnknownFunctionHint + string.Join(", ", Library.CallNames.Select(n => "@" + n));
        Push(OpenUiErrorCodes.UnknownFunction, component, "",
            $"Unknown function \"@{component}\": not a built-in or action step. The call evaluates to null", hint);
    }

    public void QueryCycle(IReadOnlyList<string> cycle) =>
        Push(OpenUiErrorCodes.QueryCycle, OpenUiBuiltins.QueryCall, "",
            $"Queries {string.Join(", ", cycle)} read each other's results, so none of them can run first. They do not run");

    /// no-root: no entry at all, an entry that gives no component, or the fallback entry (a warning).
    public void NoRoot(string component, bool notComponent, bool fallback)
    {
        string message = notComponent ? "root does not evaluate to a component"
            : fallback ? $"No root statement. Rendering the first statement that calls the root component {component}"
            : component.Length > 0 ? $"No root statement, and no statement calls the root component {component}"
            : "No root statement";
        Push(OpenUiErrorCodes.NoRoot, component, "", message, null, fallback ? OpenUiErrorCodes.SeverityWarning : null);
    }
}
