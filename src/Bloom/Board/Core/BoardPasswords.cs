using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;
using Bloom.Board.OpenUi;

namespace Bloom.Board.Core;

/// Older live cards wrote password boxes like any other input. The binding, not the spelling of the key,
/// identifies a secret. Examine the program before a value can reach a view, an undo step or a peer.
internal static class BoardPasswords
{
    public static bool TryStrip(string? program, JsonElement state, out JsonElement safe)
    {
        safe = state;
        if (state.ValueKind != JsonValueKind.Object || !state.EnumerateObject().Any()
            || program is null || !program.Contains("Input", StringComparison.Ordinal)) return false;

        var parsed = OpenUiParser.Parse(BloomBoardLibrary.Library, program);
        var inputs = parsed.Statements.SelectMany(s => s.Expression.Walk())
            .Where(n => n is { Kind: OpenUiAstKind.Call, Name: "Input", Items.Count: >= 3 }
                && n.Items[2].Kind != OpenUiAstKind.Null
                && (n.Items[2].Kind != OpenUiAstKind.String || IsPassword(n.Items[2].Text))).ToList();
        if (inputs.Count == 0) return false;

        var values = JsonNode.Parse(state.GetRawText())!.AsObject();
        var rendered = new HashSet<string>(StringComparer.Ordinal);
        bool removed = false;
        // The evaluated tree knows the exact form and binding, including aliases and repeated fields.
        var session = OpenUiSession.Open(parsed, values, BloomBoardLibrary.Functions);
        var nodes = new Stack<OpenUiNode>();
        if (session.Root is { } root) nodes.Push(root);
        while (nodes.TryPop(out var node))
        {
            foreach (var child in node.Children()) nodes.Push(child);
            if (node.Type != "Input" || !IsPassword(node.Prop("type").AsString())) continue;
            if (node.ComponentId is { } id) rendered.Add(id);
            if (node.Prop("value") is { Kind: OpenUiValueKind.Binding, Target: { } target }) removed |= values.Remove(target);
            else if (node.Prop("name").AsString() is { } name)
            {
                if (node.FormName is null or "") removed |= values.Remove(name);
                if (node.FormName is { } form && values[form] is JsonObject fields) removed |= fields.Remove(name);
            }
        }

        // A conditional can hide a previously filled input. Resolve its own arguments even when the
        // enclosing form no longer renders: its name, type and binding can themselves be expressions.
        OpenUiMaterializer? materializer = null;
        OpenUiValue Resolve(OpenUiAst expression)
        {
            materializer ??= new OpenUiMaterializer(parsed.Library, parsed.Statements.ToDictionary(s => s.Id, s => s.Expression, StringComparer.Ordinal),
                new OpenUiIssues(parsed.Library, false), new HashSet<string>(StringComparer.Ordinal), new OpenUiBudget());
            try { return session.EvaluateValue(materializer.Expr(expression)); }
            catch (OpenUiLimitException) { return OpenUiValue.Null; }
        }

        foreach (var input in inputs)
        {
            if (input.ComponentId is { } id && rendered.Contains(id)) continue;
            var hidden = Resolve(input).Node;
            if (!IsPassword(hidden?.Prop("type").AsString()) && !References(parsed, input.Items[2]).Any(n => IsPassword(n.Text)
                || n.Kind == OpenUiAstKind.StateRef && IsPassword(parsed.StateDefaults.GetValueOrDefault(n.Name)?.AsString()))) continue;
            if (hidden?.Prop("value") is { Kind: OpenUiValueKind.Binding, Target: { } target })
                removed |= values.Remove(target);
            else if (input.Items.Count > 4 && input.Items[4] is { Kind: OpenUiAstKind.StateRef or OpenUiAstKind.Assign } binding)
                removed |= values.Remove(binding.Name);
            else if ((hidden?.Prop("name").AsString() ?? input.Items[0].Text) is { Length: > 0 } field)
            {
                // A matching name in another form is not evidence of a password.
                bool inForm = false;
                foreach (var form in parsed.Statements.SelectMany(s => s.Expression.Walk()))
                {
                    if (form is not { Kind: OpenUiAstKind.Call, Name: "Form", Items.Count: > 0 }
                        || !References(parsed, form).Any(n => ReferenceEquals(n, input))) continue;
                    if (Resolve(form.Items[0]).AsString() is not { } name) continue;
                    inForm = true;
                    if (values[name] is JsonObject fields) removed |= fields.Remove(field);
                }
                if (!inForm) removed |= values.Remove(field);
            }
        }
        if (removed) safe = BoardJson.Parse(values.ToJsonString());
        return removed;
    }

    public static bool IsPassword(string? type) => string.Equals(type, "password", StringComparison.OrdinalIgnoreCase);

    private static IEnumerable<OpenUiAst> References(OpenUiProgram program, OpenUiAst expression)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var pending = new Stack<OpenUiAst>();
        pending.Push(expression);
        while (pending.TryPop(out var next))
            foreach (var node in next.Walk())
            {
                yield return node;
                if (node.Kind == OpenUiAstKind.Ref && seen.Add(node.Name)
                    && program.Statements.FirstOrDefault(s => s.Id == node.Name) is { } statement) pending.Push(statement.Expression);
            }
    }

    /// A state op needs its card's current program. A whole card or payload can supply a newer one itself.
    public static BoardOp Strip(BoardOp op, string? program)
    {
        if (op.Value is not { ValueKind: JsonValueKind.Object } value) return op;
        if (op.Kind == OpKind.SetField && op.Field == BoardUiOps.StateField)
            return TryStrip(program, value, out var safe) ? op with { Value = safe } : op;

        var ui = value;
        if (op.Kind == OpKind.UpsertItem)
        {
            if (!value.TryGetProperty("ui", out ui) || ui.ValueKind != JsonValueKind.Object) return op;
        }
        else if (op.Kind != OpKind.SetField || op.Field != BoardUiOps.PayloadField) return op;
        if (!ui.TryGetProperty("state", out var state)) return op;
        if (ui.TryGetProperty("program", out var source) && source.ValueKind == JsonValueKind.String) program = source.GetString();
        if (!TryStrip(program, state, out var clean)) return op;
        var copy = JsonNode.Parse(value.GetRawText())!;
        (op.Kind == OpKind.UpsertItem ? copy["ui"]! : copy)["state"] = JsonNode.Parse(clean.GetRawText());
        return op with { Value = BoardJson.Parse(copy.ToJsonString()) };
    }
}
