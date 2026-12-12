using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Board.OpenUi;

/// Lowers parsed statements into the program tree in one pass: references resolve (a cycle or a missing name is
/// unresolved), a component call maps its arguments to props by position and is checked against the schema,
/// literals become values, and everything that must run later (state reads, operators, built-ins, library
/// functions, actions) stays an expression. A Query or Mutation reference becomes a runtime reference.
///
/// A statement used many times materializes once per pass, so shared references cannot grow exponentially and
/// report their errors once. A result that met an unresolved reference depends on the path, so it is not kept.
internal sealed class OpenUiMaterializer
{
    /// No @Each loop variable in scope.
    private static readonly IReadOnlySet<string> NoScope = new HashSet<string>(StringComparer.Ordinal);

    private readonly OpenUiLibrary _library;
    private readonly IReadOnlyDictionary<string, OpenUiAst> _syms;
    private readonly OpenUiIssues _issues;
    private readonly HashSet<string> _unreached;
    private readonly OpenUiBudget _budget;
    private readonly HashSet<string> _visiting = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenUiValue> _valueMemo = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenUiAst> _exprMemo = new(StringComparer.Ordinal);

    public OpenUiMaterializer(OpenUiLibrary library, IReadOnlyDictionary<string, OpenUiAst> syms, OpenUiIssues issues,
        HashSet<string> unreached, OpenUiBudget budget)
    {
        _library = library;
        _syms = syms;
        _issues = issues;
        _unreached = unreached;
        _budget = budget;
    }

    /// Names that did not resolve, in the order they were met (with repeats).
    public List<string> Unresolved { get; } = [];

    /// Runs fn with errors naming the given statement.
    public T InStatement<T>(string id, Func<T> fn)
    {
        string? previous = _issues.StatementId;
        _issues.StatementId = id;
        try
        {
            return fn();
        }
        finally
        {
            _issues.StatementId = previous;
        }
    }

    private bool IsRuntimeCall(string name) => _library.Call(name) is not null || OpenUiBuiltins.IsReservedCall(name);

    // References

    private OpenUiValue ResolveValue(string name)
    {
        if (Unknown(name)) return OpenUiValue.Null;
        if (RuntimeRef(name) is { } runtime) return OpenUiValue.Expr(runtime);
        if (_valueMemo.TryGetValue(name, out var memo)) return memo;
        return Resolve(name, () =>
        {
            var value = Value(_syms[name]);
            return value.Kind == OpenUiValueKind.Node ? OpenUiValue.OfNode(value.Node!.WithStatementId(name)) : value;
        }, _valueMemo);
    }

    private OpenUiAst ResolveExpr(string name)
    {
        if (Unknown(name)) return OpenUiAst.Placeholder(name);
        if (RuntimeRef(name) is { } runtime) return runtime;
        if (_exprMemo.TryGetValue(name, out var memo)) return memo;
        return Resolve(name, () => Expr(_syms[name], NoScope), _exprMemo);
    }

    /// A name that is missing, or that is being resolved further up (a cycle), is unresolved.
    private bool Unknown(string name)
    {
        if (!_visiting.Contains(name) && _syms.ContainsKey(name)) return false;
        Unresolved.Add(name);
        return true;
    }

    private OpenUiAst? RuntimeRef(string name)
    {
        _unreached.Remove(name);
        var target = _syms[name];
        if (target.Kind != OpenUiAstKind.Call || !OpenUiBuiltins.IsReservedCall(target.Name)) return null;
        return new OpenUiAst(OpenUiAstKind.RuntimeRef) { Name = name, IsMutation = target.Name == OpenUiBuiltins.MutationCall };
    }

    private T Resolve<T>(string name, Func<T> fn, Dictionary<string, T> memo)
    {
        _visiting.Add(name);
        _budget.Enter();
        try
        {
            int before = Unresolved.Count;
            var value = InStatement(name, fn);
            if (Unresolved.Count == before) memo[name] = value;
            return value;
        }
        finally
        {
            _budget.Exit();
            _visiting.Remove(name);
        }
    }

    // Calls

    /// Arguments named by the params' positions; extra arguments are dropped.
    public static Dictionary<string, OpenUiAst> NameArgs(IReadOnlyList<OpenUiAst> args, IReadOnlyList<OpenUiParam> ps)
    {
        var named = new Dictionary<string, OpenUiAst>(StringComparer.Ordinal);
        for (int i = 0; i < ps.Count && i < args.Count; i++) named[ps[i].Name] = args[i];
        return named;
    }

    /// A library function's or action's literal arguments checked against its params, so `@Upper(3)` is a
    /// type-mismatch at parse time. Null when the call is invalid: a required argument is missing or does not fit,
    /// or, for an action, any argument was reported (an action never runs with a value the model did not write).
    private Dictionary<string, OpenUiAst>? MapCallArgs(string name, IReadOnlyList<OpenUiAst> args, OpenUiCallDef def)
    {
        if (args.Count > def.Params.Count) _issues.ExcessArgs(name, def.Params.Count, args.Count);
        var mapped = NameArgs(args, def.Params);
        bool invalid = false;
        int errorsBefore = _issues.Errors.Count;
        foreach (var p in def.Params)
        {
            bool given = mapped.TryGetValue(p.Name, out var arg);
            var literal = given ? Literal(arg!) : OpenUiValue.Null;
            if (literal is null) continue;
            if (literal.IsNull)
            {
                if (!p.Required || p.HasDefault) continue;
                _issues.MissingRequired(name, "/" + p.Name, given, def.Params);
                invalid = true;
                continue;
            }
            var next = OpenUiSchema.Validate(literal, p.Schema, name, "/" + p.Name, _issues);
            if (next is null && !OpenUiSchema.ResolveInvalid(p.Required, p.HasDefault, p.Default, out next))
            {
                invalid = true;
                continue;
            }
            if (next is null) mapped.Remove(p.Name);
            else if (!ReferenceEquals(next, literal)) mapped[p.Name] = OpenUiAst.Constant(next);
        }
        if (def.Kind == OpenUiCallKind.Action && _issues.Errors.Count > errorsBefore) invalid = true;
        return invalid ? null : mapped;
    }

    /// The value of a literal expression (strings, numbers, booleans, null, and lists and objects of them), or null
    /// when the expression is not a literal.
    public static OpenUiValue? Literal(OpenUiAst node)
    {
        switch (node.Kind)
        {
            case OpenUiAstKind.String:
                return OpenUiValue.Str(node.Text);
            case OpenUiAstKind.Number:
                return OpenUiValue.Num(node.Number);
            case OpenUiAstKind.Boolean:
                return OpenUiValue.Bool(node.Boolean);
            case OpenUiAstKind.Null:
                return OpenUiValue.Null;
            case OpenUiAstKind.Constant:
                return node.Value;
            case OpenUiAstKind.Array:
                var items = new List<OpenUiValue>(node.Items.Count);
                foreach (var item in node.Items)
                {
                    if (Literal(item) is not { } v) return null;
                    items.Add(v);
                }
                return OpenUiValue.Array(items);
            case OpenUiAstKind.Object:
                var fields = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
                foreach (var (key, entry) in node.Entries)
                {
                    if (Literal(entry) is not { } v) return null;
                    if (!OpenUiValue.IsForbiddenKey(key)) fields[key] = v;
                }
                return OpenUiValue.Object(fields);
            default:
                return null;
        }
    }

    /// A built-in, library function or action call with its arguments named. An invalid library call becomes null,
    /// an invalid action an empty plan (a no-op).
    private OpenUiAst Call(OpenUiAst node, Func<OpenUiAst, OpenUiAst> arg)
    {
        var args = node.Items.Select(arg).ToArray();
        var def = _library.Call(node.Name);
        if (def is null || def.Lazy) return node with { Items = args };
        var named = def.Builtin ? NameArgs(args, def.Params) : MapCallArgs(node.Name, args, def);
        if (named is not null) return node with { Items = args, Named = named, WrittenIn = _issues.StatementId };
        return def.Kind == OpenUiCallKind.Action
            ? OpenUiAst.Call(OpenUiBuiltins.ActionCall, [new OpenUiAst(OpenUiAstKind.Array)])
            : OpenUiAst.NullLiteral;
    }

    /// @Each(list, item, template): the loop variable is in scope inside the template, so it does not resolve as a
    /// statement. Null when the call is not a well-formed @Each.
    private OpenUiAst? Each(OpenUiAst node, IReadOnlySet<string> scope)
    {
        var def = _library.Call(node.Name);
        if (def is not { Kind: OpenUiCallKind.Function, Lazy: true } || node.Items.Count < 3) return null;
        if (EachVariable(node.Items[1]) is not { } variable) return null;
        var inner = new HashSet<string>(scope, StringComparer.Ordinal) { variable };
        return node with { Items = node.Items.Select((a, i) => i == 1 ? a : Expr(a, inner)).ToArray() };
    }

    /// The loop variable of @Each: a bare name or a string.
    public static string? EachVariable(OpenUiAst node) => node.Kind switch
    {
        OpenUiAstKind.Ref => node.Name,
        OpenUiAstKind.String when node.Text.Length > 0 => node.Text,
        _ => null,
    };

    // Expressions

    /// An expression with references resolved and component calls given named props, kept for evaluation.
    public OpenUiAst Expr(OpenUiAst node) => Expr(node, NoScope);

    private OpenUiAst Expr(OpenUiAst node, IReadOnlySet<string> scope)
    {
        _budget.Step();
        _budget.Enter();
        try
        {
            return ExprCore(node, scope);
        }
        finally
        {
            _budget.Exit();
        }
    }

    private OpenUiAst ExprCore(OpenUiAst node, IReadOnlySet<string> scope)
    {
        switch (node.Kind)
        {
            case OpenUiAstKind.Ref:
                return scope.Contains(node.Name) ? node : ResolveExpr(node.Name);
            case OpenUiAstKind.Call:
                if (node.IsFunction && !IsRuntimeCall(node.Name))
                {
                    _issues.UnknownFunction(node.Name);
                    return OpenUiAst.NullLiteral;
                }
                if (Each(node, scope) is { } each) return each;
                if (IsRuntimeCall(node.Name)) return Call(node, a => Expr(a, scope));
                var args = node.Items.Select(a => Expr(a, scope)).ToArray();
                if (_library.Component(node.Name) is { } spec) return node with { Items = args, Named = NameArgs(args, spec.Params) };
                // An unknown component in a computed expression stays for the error to point at and renders nothing.
                _issues.UnknownComponent(node.Name);
                return node with { Items = args };
            case OpenUiAstKind.Array:
                return node with { Items = node.Items.Select(e => Expr(e, scope)).ToArray() };
            case OpenUiAstKind.Object:
                return node with { Entries = node.Entries.Select(e => new KeyValuePair<string, OpenUiAst>(e.Key, Expr(e.Value, scope))).ToArray() };
            case OpenUiAstKind.Binary:
                return node with { Left = Expr(node.Left!, scope), Right = Expr(node.Right!, scope) };
            case OpenUiAstKind.Ternary:
                return node with { Left = Expr(node.Left!, scope), Right = Expr(node.Right!, scope), Other = Expr(node.Other!, scope) };
            case OpenUiAstKind.Unary:
            case OpenUiAstKind.Member:
            case OpenUiAstKind.Assign:
                return node with { Left = Expr(node.Left!, scope) };
            case OpenUiAstKind.Index:
                return node with { Left = Expr(node.Left!, scope), Right = Expr(node.Right!, scope) };
            default:
                return node;
        }
    }

    // Values

    /// A value: a component node (props mapped and checked), a literal value, or an expression for what runs later.
    /// Null for a placeholder, an unresolved reference and a dropped component.
    public OpenUiValue Value(OpenUiAst node)
    {
        _budget.Step();
        _budget.Enter();
        try
        {
            return ValueCore(node);
        }
        finally
        {
            _budget.Exit();
        }
    }

    private OpenUiValue ValueCore(OpenUiAst node)
    {
        switch (node.Kind)
        {
            case OpenUiAstKind.Ref:
                return ResolveValue(node.Name);
            case OpenUiAstKind.String:
                return OpenUiValue.Str(node.Text);
            case OpenUiAstKind.Number:
                return OpenUiValue.Num(node.Number);
            case OpenUiAstKind.Boolean:
                return OpenUiValue.Bool(node.Boolean);
            case OpenUiAstKind.Null:
            case OpenUiAstKind.Placeholder:
                return OpenUiValue.Null;
            case OpenUiAstKind.Constant:
                return node.Value!;
            case OpenUiAstKind.Array:
                var items = new List<OpenUiValue>(node.Items.Count);
                foreach (var e in node.Items)
                {
                    // Unresolved references and dropped components leave the list; a written null stays.
                    if (e.Kind == OpenUiAstKind.Placeholder) continue;
                    var value = Value(e);
                    if (value.IsNull && e.Kind is OpenUiAstKind.Call or OpenUiAstKind.Ref) continue;
                    items.Add(value);
                }
                return OpenUiValue.Array(items);
            case OpenUiAstKind.Object:
                var fields = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
                foreach (var (key, entry) in node.Entries)
                {
                    var field = Value(entry);
                    if (!OpenUiValue.IsForbiddenKey(key)) fields[key] = field;
                }
                return OpenUiValue.Object(fields);
            case OpenUiAstKind.Call:
                return CallValue(node);
            default:
                return OpenUiValue.Expr(Expr(node, NoScope));
        }
    }

    private OpenUiValue CallValue(OpenUiAst node)
    {
        string name = node.Name;
        if (node.IsFunction && !IsRuntimeCall(name))
        {
            _issues.UnknownFunction(name);
            return OpenUiValue.Null;
        }
        if (OpenUiBuiltins.IsReservedCall(name))
        {
            _issues.InlineReserved(name);
            return OpenUiValue.Null;
        }
        if (IsRuntimeCall(name)) return OpenUiValue.Expr(Each(node, NoScope) ?? Call(node, a => Expr(a, NoScope)));
        if (_library.Component(name) is not { } spec)
        {
            _issues.UnknownComponent(name);
            return OpenUiValue.Null;
        }
        _budget.Node();
        var props = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
        // Set when a required prop holds invalid data with no default: the one case that drops the component.
        bool drop = false;
        for (int i = 0; i < spec.Params.Count && i < node.Items.Count; i++)
        {
            var p = spec.Params[i];
            var value = Value(node.Items[i]);
            props[p.Name] = value;
            if (p.Schema is null) continue;
            var next = OpenUiSchema.Validate(value, p.Schema, name, "/" + p.Name, _issues);
            if (next is null && !OpenUiSchema.ResolveInvalid(p.Required, p.HasDefault, p.Default, out next))
            {
                drop = true;
                continue;
            }
            if (next is null) props.Remove(p.Name);
            else props[p.Name] = next;
        }
        if (node.Items.Count > spec.Params.Count) _issues.ExcessArgs(name, spec.Params.Count, node.Items.Count);
        var missing = spec.Params.Where(p => p.Required && (!props.TryGetValue(p.Name, out var v) || v.IsNull)).ToList();
        bool dropMissing = false;
        foreach (var p in missing)
        {
            if (p.HasDefault)
            {
                props[p.Name] = p.Default;
                continue;
            }
            _issues.MissingRequired(name, "/" + p.Name, props.ContainsKey(p.Name), spec.Params);
            dropMissing = true;
        }
        if (dropMissing || drop) return OpenUiValue.Null;
        return OpenUiValue.OfNode(new OpenUiNode(name, props, null, node.ComponentId, false));
    }
}
