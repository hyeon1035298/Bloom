using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// One parsed statement: its name, its kind and its expression. Component calls in the expression carry their
/// ComponentId: the statement's own call its name, an inline one `name.n`.
internal sealed class OpenUiStatement
{
    private OpenUiStatement(string id, OpenUiStatementKind kind, OpenUiAst expression)
    {
        Id = id;
        Kind = kind;
        Expression = expression;
    }

    public string Id { get; }

    public OpenUiStatementKind Kind { get; }

    /// The expression; for a query or mutation the Query(...) or Mutation(...) call itself.
    public OpenUiAst Expression { get; }

    /// Classifies a split statement. A Query or Mutation call is checked first, so `$q = Query(...)` is a query.
    public static OpenUiStatement From(OpenUiRawStatement raw)
    {
        var expr = OpenUiExpressionParser.Parse(raw.Tokens);
        var kind = expr.Kind == OpenUiAstKind.Call && expr.Name == OpenUiBuiltins.QueryCall ? OpenUiStatementKind.Query
            : expr.Kind == OpenUiAstKind.Call && expr.Name == OpenUiBuiltins.MutationCall ? OpenUiStatementKind.Mutation
            : raw.IdKind == OpenUiTokenKind.StateName ? OpenUiStatementKind.State
            : OpenUiStatementKind.Value;
        int n = 0;
        return new OpenUiStatement(raw.Id, kind, Stamp(expr, raw.Id, true, ref n));
    }

    /// A call to a library component: not an `@` call, a built-in, Query or Mutation.
    public static bool IsComponentCall(OpenUiAst? node) =>
        node is { Kind: OpenUiAstKind.Call, IsFunction: false } && !OpenUiBuiltins.IsBuiltinCall(node.Name) && !OpenUiBuiltins.IsReservedCall(node.Name);

    /// Names the component calls, depth first in written order.
    private static OpenUiAst Stamp(OpenUiAst node, string id, bool top, ref int n)
    {
        string? componentId = IsComponentCall(node) ? (top ? id : id + "." + n++.ToString(System.Globalization.CultureInfo.InvariantCulture)) : null;
        var items = StampAll(node.Items, id, ref n);
        List<KeyValuePair<string, OpenUiAst>>? entries = null;
        for (int i = 0; i < node.Entries.Count; i++)
        {
            var (key, value) = node.Entries[i];
            var next = Stamp(value, id, false, ref n);
            if (entries is null && ReferenceEquals(next, value)) continue;
            entries ??= [.. node.Entries];
            entries[i] = new(key, next);
        }
        var left = node.Left is null ? null : Stamp(node.Left, id, false, ref n);
        var right = node.Right is null ? null : Stamp(node.Right, id, false, ref n);
        var other = node.Other is null ? null : Stamp(node.Other, id, false, ref n);
        if (componentId is null && ReferenceEquals(items, node.Items) && entries is null
            && ReferenceEquals(left, node.Left) && ReferenceEquals(right, node.Right) && ReferenceEquals(other, node.Other))
        {
            return node;
        }
        return node with
        {
            ComponentId = componentId ?? node.ComponentId,
            Items = items,
            Entries = entries ?? node.Entries,
            Left = left,
            Right = right,
            Other = other,
        };
    }

    private static IReadOnlyList<OpenUiAst> StampAll(IReadOnlyList<OpenUiAst> items, string id, ref int n)
    {
        OpenUiAst[]? copy = null;
        for (int i = 0; i < items.Count; i++)
        {
            var next = Stamp(items[i], id, false, ref n);
            if (copy is null && ReferenceEquals(next, items[i])) continue;
            copy ??= [.. items];
            copy[i] = next;
        }
        return copy ?? items;
    }
}
