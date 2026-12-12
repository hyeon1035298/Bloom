using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace Bloom.Board.OpenUi;

/// The batch parser (spec/language.md, sections 1 to 2 and 8): prepares the text, splits it into statements (a
/// later definition of a name wins and keeps the first one's place), picks the entry, and materializes the program
/// tree. The streaming parser builds its results with the same Build, so streaming equals parsing.
internal static class OpenUiParser
{
    private const string RootStatement = "root";
    private const string ParseFailedHint = "The entire response must be valid openui-lang code starting with root = ";
    private const string DefaultRootName = "Root";

    public static OpenUiProgram Parse(OpenUiLibrary library, string input) => Guard(library, input, true, () =>
    {
        string text = OpenUiText.Prepare(input);
        if (text.Length == 0) return Empty(library, false, false);
        var (closed, incomplete) = OpenUiStatements.AutoClose(text);
        var raws = OpenUiStatements.Split(OpenUiLexer.Tokenize(closed));
        CheckCount(raws.Count);
        var statements = new OrderedDictionary<string, OpenUiStatement>(StringComparer.Ordinal);
        foreach (var raw in raws) statements[raw.Id] = OpenUiStatement.From(raw);
        if (statements.Count == 0) return Empty(library, incomplete, true);
        return Build(library, statements, incomplete);
    });

    /// Runs a parse inside the limits: text over MaxProgramBytes is refused before it is read, a limit met while
    /// parsing refuses the whole program, and any other failure is a parse-exception (the client must never crash).
    public static OpenUiProgram Guard(OpenUiLibrary library, string input, bool complete, Func<OpenUiProgram> parse)
    {
        if (Encoding.UTF8.GetByteCount(input) > OpenUiLimits.MaxProgramBytes)
        {
            return Refused(library, OpenUiError.Limit(OpenUiErrorCodes.SizeLimit,
                "The program is larger than " + OpenUiLimits.MaxProgramBytes.ToString(CultureInfo.InvariantCulture) + " bytes"), !complete);
        }
        try
        {
            return parse();
        }
        catch (OpenUiLimitException e)
        {
            return Refused(library, e.ToError(), !complete);
        }
        catch (Exception e)
        {
            return Refused(library, new OpenUiError(OpenUiErrorCodes.SourceParser, OpenUiErrorCodes.ParseException,
                "Parser crashed: " + e.Message, Hint: "The response may contain syntax the parser cannot handle"), !complete);
        }
    }

    public static void CheckCount(int count)
    {
        if (count > OpenUiLimits.MaxStatements)
        {
            throw new OpenUiLimitException(OpenUiErrorCodes.SizeLimit,
                "The program has more than " + OpenUiLimits.MaxStatements.ToString(CultureInfo.InvariantCulture) + " statements");
        }
    }

    private static OpenUiProgram Refused(OpenUiLibrary library, OpenUiError error, bool incomplete) =>
        new() { Library = library, Errors = [error], Incomplete = incomplete, Refused = true };

    /// A result with no statements. A finished text that had content but no statement is parse-failed (fatal).
    public static OpenUiProgram Empty(OpenUiLibrary library, bool incomplete, bool failed) => new()
    {
        Library = library,
        Incomplete = incomplete,
        Errors = failed
            ? [new OpenUiError(OpenUiErrorCodes.SourceParser, OpenUiErrorCodes.ParseFailed, "Response could not be parsed as valid openui-lang",
                Hint: ParseFailedHint + (library.Root ?? DefaultRootName) + "(...)")]
            : [],
    };

    /// The program from statements already split and classified. `partialName` is a `$name` that ends streamed text
    /// and may still be growing (`$d` of `$dishes`): the pending statements do not declare it.
    public static OpenUiProgram Build(OpenUiLibrary library, OrderedDictionary<string, OpenUiStatement> statements, bool incomplete,
        string? partialName = null, IReadOnlySet<OpenUiStatement>? pending = null)
    {
        var entry = PickEntry(statements, library.Root);
        var syms = statements.ToDictionary(s => s.Key, s => s.Value.Expression, StringComparer.Ordinal);
        var unreached = statements.Where(s => s.Key != entry?.Id && s.Value.Kind == OpenUiStatementKind.Value)
            .Select(s => s.Key).ToHashSet(StringComparer.Ordinal);
        var issues = new OpenUiIssues(library, incomplete) { StatementId = entry?.Id };
        var budget = new OpenUiBudget();
        var m = new OpenUiMaterializer(library, syms, issues, unreached, budget);

        OpenUiNode? root = null;
        OpenUiAst? rootExpression = null;
        if (entry is not null)
        {
            var value = m.Value(syms[entry.Id]);
            if (value.Kind == OpenUiValueKind.Node) root = value.Node!.WithStatementId(entry.Id);
            else if (value.Kind == OpenUiValueKind.Expression && value.Expression!.Walk().Any(OpenUiStatement.IsComponentCall)) rootExpression = value.Expression;
        }

        var defaults = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
        var queries = new List<OpenUiDataStatement>();
        var mutations = new List<OpenUiDataStatement>();
        foreach (var statement in statements.Values)
        {
            switch (statement.Kind)
            {
                case OpenUiStatementKind.State:
                    defaults[statement.Id] = StateDefault(m.InStatement(statement.Id, () => m.Value(statement.Expression)), defaults, library, budget);
                    break;
                case OpenUiStatementKind.Query:
                case OpenUiStatementKind.Mutation:
                    var args = m.InStatement(statement.Id, () => statement.Expression.Items.Select(m.Expr).ToArray());
                    var at = (int i) => i < args.Length ? args[i] : null;
                    bool isMutation = statement.Kind == OpenUiStatementKind.Mutation;
                    var data = new OpenUiDataStatement(statement.Id, isMutation, at(0), at(1), isMutation ? null : at(2));
                    if (isMutation)
                    {
                        mutations.Add(data);
                        break;
                    }
                    queries.Add(data with
                    {
                        Deps = Names(at(1), OpenUiAstKind.StateRef),
                        WaitFor = [.. Names(at(0), OpenUiAstKind.RuntimeRef).Concat(Names(at(1), OpenUiAstKind.RuntimeRef)).Distinct()],
                    });
                    break;
            }
        }
        foreach (var cycle in QueryCycles(queries))
        {
            issues.StatementId = cycle[0];
            issues.QueryCycle(cycle);
        }

        // Any $name read but not declared is declared with the default null.
        foreach (var statement in statements.Values)
        {
            var nodes = statement.Kind is OpenUiStatementKind.Query or OpenUiStatementKind.Mutation ? statement.Expression.Items : [statement.Expression];
            foreach (string name in nodes.SelectMany(n => Names(n, OpenUiAstKind.StateRef)))
            {
                if (name == partialName && pending is not null && pending.Contains(statement)) continue;
                defaults.TryAdd(name, OpenUiValue.Null);
            }
        }

        // Streaming consumers drop parser errors until the stream ends, so this reads as a stream-end check.
        issues.StatementId = entry?.Id;
        string component = library.Root ?? "";
        if (entry is null) issues.NoRoot(component, false, false);
        else if (root is null && rootExpression is null && !ResolvesToComponentCall(syms[entry.Id], syms)) issues.NoRoot(component, true, false);
        else if (entry.Fallback) issues.NoRoot(component, false, root is not null);

        return new OpenUiProgram
        {
            Library = library,
            Root = root,
            RootExpression = rootExpression,
            EntryId = entry?.Id,
            Errors = issues.Errors,
            Unresolved = m.Unresolved.Distinct().ToArray(),
            // With no entry nothing is reachable; no-root alone describes the problem.
            Orphans = entry is null ? [] : statements.Keys.Where(unreached.Contains).ToArray(),
            Incomplete = incomplete,
            Statements = statements.Values.ToArray(),
            StateDefaults = defaults,
            Queries = queries,
            Mutations = mutations,
        };
    }

    private sealed record Entry(string Id, bool Fallback);

    /// The entry: the `root` statement, else the first value statement that calls the library's root component.
    private static Entry? PickEntry(OrderedDictionary<string, OpenUiStatement> statements, string? rootName)
    {
        if (statements.ContainsKey(RootStatement)) return new Entry(RootStatement, false);
        foreach (var s in statements.Values)
        {
            if (s.Kind == OpenUiStatementKind.Value && OpenUiStatement.IsComponentCall(s.Expression) && s.Expression.Name == rootName) return new Entry(s.Id, true);
        }
        return null;
    }

    /// Follows references to the entry's value: a component call that did not render was dropped by validation.
    private static bool ResolvesToComponentCall(OpenUiAst? node, Dictionary<string, OpenUiAst> syms)
    {
        var seen = new HashSet<string>(StringComparer.Ordinal);
        while (node is { Kind: OpenUiAstKind.Ref } && seen.Add(node.Name)) node = syms.GetValueOrDefault(node.Name);
        return OpenUiStatement.IsComponentCall(node);
    }

    /// The distinct names of the given reference kind in an expression.
    private static IReadOnlyList<string> Names(OpenUiAst? node, OpenUiAstKind kind) =>
        node is null ? [] : node.Walk().Where(n => n.Kind == kind && (kind != OpenUiAstKind.RuntimeRef || !n.IsMutation)).Select(n => n.Name).Distinct().ToArray();

    /// Queries that read each other's results, directly or around a loop, can never run first. Each loop found, its
    /// members in statement order (a query that reads itself is a loop of one).
    private static List<List<string>> QueryCycles(List<OpenUiDataStatement> queries)
    {
        var order = queries.Select((q, i) => (q.Id, i)).ToDictionary(x => x.Id, x => x.i, StringComparer.Ordinal);
        var reads = queries.ToDictionary(q => q.Id, q => q.WaitFor, StringComparer.Ordinal);
        var done = new HashSet<string>(StringComparer.Ordinal);
        var path = new List<string>();
        var cycles = new List<List<string>>();
        void Visit(string id)
        {
            path.Add(id);
            foreach (string dep in reads[id])
            {
                int at = path.IndexOf(dep);
                if (at >= 0) cycles.Add([.. path.Skip(at).OrderBy(n => order[n])]);
                else if (reads.ContainsKey(dep) && !done.Contains(dep)) Visit(dep);
            }
            path.RemoveAt(path.Count - 1);
            done.Add(id);
        }
        foreach (var q in queries)
        {
            if (!done.Contains(q.Id)) Visit(q.Id);
        }
        return cycles;
    }

    /// A state default is evaluated once, with the defaults declared above it; query results read as null. Library
    /// functions and actions run only in the client, so a default calling one (or any non-function call) is null.
    private static OpenUiValue StateDefault(OpenUiValue value, IReadOnlyDictionary<string, OpenUiValue> declared, OpenUiLibrary library, OpenUiBudget budget)
    {
        switch (value.Kind)
        {
            case OpenUiValueKind.Expression:
                bool builtinOnly = value.Expression!.Walk().All(n => n.Kind != OpenUiAstKind.Call
                    || (OpenUiBuiltins.Calls.TryGetValue(n.Name, out var def) && def.Kind == OpenUiCallKind.Function));
                if (!builtinOnly) return OpenUiValue.Null;
                var evaluator = new OpenUiEvaluator(library, null, budget)
                {
                    GetState = name => declared.GetValueOrDefault(name) ?? OpenUiValue.Null,
                };
                return evaluator.Evaluate(value.Expression!);
            case OpenUiValueKind.Array:
                return OpenUiValue.Array(value.Items.Select(item => StateDefault(item, declared, library, budget)).ToArray());
            case OpenUiValueKind.Object:
                var fields = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
                foreach (var (key, field) in value.Fields) fields[key] = StateDefault(field, declared, library, budget);
                return OpenUiValue.Object(fields);
            default:
                return value;
        }
    }
}
