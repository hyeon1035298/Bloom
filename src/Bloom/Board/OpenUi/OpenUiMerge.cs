using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Board.OpenUi;

/// Incremental editing (spec/language.md, section 7): a model's patch holds only the changed statements, merged into
/// the current program by name. A patch statement replaces the one of the same name in place or is appended; a
/// top-level `name = null` deletes it. Afterwards statements the entry cannot reach are removed, unless there is no
/// `root` statement; reachability starts, as for orphans, from `root`, every state declaration and every query and
/// mutation, so state declarations always stay. Both texts are read as the parser reads them.
internal static class OpenUiMerge
{
    private const string RootStatement = "root";

    private sealed record Source(string Raw, OpenUiAst Expression);

    /// The merged program text, one statement per entry in order.
    public static string Merge(string existing, string patch)
    {
        var current = Statements(existing);
        var changes = Statements(patch);
        if (current.Count == 0) return string.Join("\n", changes.Values.Select(s => s.Raw));
        if (changes.Count == 0) return existing;
        foreach (var (id, change) in changes)
        {
            if (change.Expression.Kind == OpenUiAstKind.Null) current.Remove(id);
            else current[id] = change;
        }
        Collect(current);
        return string.Join("\n", current.Values.Select(s => s.Raw));
    }

    /// Each statement's source text (from its name to the newline that ends it) and expression, by name; a later
    /// statement of the same name replaces the earlier one in its place.
    private static OrderedDictionary<string, Source> Statements(string text)
    {
        string prepared = OpenUiText.Prepare(text);
        var statements = new OrderedDictionary<string, Source>(StringComparer.Ordinal);
        foreach (var raw in OpenUiStatements.Split(OpenUiLexer.Tokenize(prepared)))
        {
            OpenUiAst expression;
            try
            {
                expression = OpenUiExpressionParser.Parse(raw.Tokens);
            }
            catch (OpenUiLimitException)
            {
                // Kept as written with no references; parsing the merged program reports the limit.
                expression = OpenUiAst.Placeholder(raw.Id);
            }
            statements[raw.Id] = new Source(OpenUiCoercion.JsTrimEnd(prepared[raw.Start..Math.Max(raw.Start, raw.End)]), expression);
        }
        return statements;
    }

    /// Removes what `root`, the state declarations, the queries and the mutations do not reach.
    private static void Collect(OrderedDictionary<string, Source> statements)
    {
        if (!statements.ContainsKey(RootStatement)) return;
        var reachable = new HashSet<string>(StringComparer.Ordinal);
        var queue = new Stack<string>();
        foreach (var (id, source) in statements)
        {
            bool seed = id == RootStatement || id.StartsWith('$')
                || (source.Expression.Kind == OpenUiAstKind.Call && OpenUiBuiltins.IsReservedCall(source.Expression.Name));
            if (seed && reachable.Add(id)) queue.Push(id);
        }
        while (queue.Count > 0)
        {
            foreach (var node in statements[queue.Pop()].Expression.Walk())
            {
                if (node.Kind == OpenUiAstKind.Ref && statements.ContainsKey(node.Name) && reachable.Add(node.Name)) queue.Push(node.Name);
            }
        }
        foreach (string id in statements.Keys.Where(id => !reachable.Contains(id)).ToList()) statements.Remove(id);
    }
}
