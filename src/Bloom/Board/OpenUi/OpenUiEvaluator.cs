using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Board.OpenUi;

/// Evaluates the program tree (spec/language.md, sections 3 and 6): expressions with ECMAScript coercion, the
/// built-in functions and @Each, library functions (arguments and result checked against their schemas), and action
/// calls, which become plans of steps. A component's props are evaluated one by one; a prop whose evaluation fails
/// is null and reported as runtime-error, while a limit stops the whole render.
internal sealed class OpenUiEvaluator
{
    /// The variable a binding's write expression (`$name = expr`) reads the user's new value from.
    public const string ValueVariable = "$value";

    private readonly OpenUiLibrary _library;
    private readonly OpenUiFunctions _functions;
    private readonly OpenUiBudget _budget;
    private OpenUiValue? _value;

    // The component and prop being evaluated, for runtime-error.
    private string? _component;
    private string? _statementId;
    private string _prop = "";

    public OpenUiEvaluator(OpenUiLibrary library, OpenUiFunctions? functions, OpenUiBudget budget)
    {
        _library = library;
        _functions = functions ?? OpenUiFunctions.Empty;
        _budget = budget;
    }

    /// Reads a `$name` from the state store.
    public Func<string, OpenUiValue> GetState { get; init; } = _ => OpenUiValue.Null;

    /// Reads a query's or mutation's result by statement name.
    public Func<string, OpenUiValue> ResolveRef { get; init; } = _ => OpenUiValue.Null;

    /// Runtime errors met so far.
    public List<OpenUiError> Errors { get; } = [];

    public OpenUiValue Evaluate(OpenUiAst node) => Eval(node);

    /// Evaluates a binding's write expression with `$value` set to what the user entered.
    public OpenUiValue EvaluateWrite(OpenUiAst node, OpenUiValue value)
    {
        var previous = _value;
        _value = value;
        try
        {
            return Eval(node);
        }
        finally
        {
            _value = previous;
        }
    }

    /// Reports a runtime error under the statement the failing call is written in, or else the component's.
    private void Report(string message, string? writtenIn = null)
    {
        Errors.Add(new OpenUiError(OpenUiErrorCodes.SourceRuntime, OpenUiErrorCodes.RuntimeError,
            _component is null ? message : $"Evaluating prop \"{_prop}\" on {_component} failed: {message}",
            writtenIn ?? _statementId, _component, Hint: _component is null ? null : $"Check the expression used for prop \"{_prop}\""));
    }

    // Components

    /// A materialized component with every prop evaluated. A prop that fails is null and reported; a limit is
    /// rethrown, since the render as a whole is refused.
    public OpenUiNode EvaluateNode(OpenUiNode node)
    {
        if (node.IsEvaluated) return node;
        _budget.Node();
        var spec = _library.Component(node.Type);
        var (component, statementId, prop) = (_component, _statementId, _prop);
        _component = node.Type;
        _statementId = node.StatementId;
        var props = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
        try
        {
            foreach (var (key, value) in node.Props)
            {
                _prop = key;
                try
                {
                    props[key] = Prop(value, spec?.Bindable.Contains(key) == true);
                }
                catch (Exception e) when (e is not OpenUiLimitException)
                {
                    props[key] = OpenUiValue.Null;
                    Report(e.Message);
                }
            }
        }
        finally
        {
            (_component, _statementId, _prop) = (component, statementId, prop);
        }
        return new OpenUiNode(node.Type, props, node.StatementId, node.ComponentId, true);
    }

    /// One prop: a bindable prop given a `$variable` becomes a binding (the variable and its value); any other prop
    /// gets values only.
    private OpenUiValue Prop(OpenUiValue value, bool bindable)
    {
        // A statement referenced twice at every level shares its value, so walking it doubles at every level: each
        // value visited counts as a step.
        _budget.Step();
        switch (value.Kind)
        {
            case OpenUiValueKind.Expression:
                var ast = value.Expression!;
                if (bindable && ast.Kind == OpenUiAstKind.StateRef) return OpenUiValue.Bind(ast.Name, Eval(ast));
                var result = Eval(ast);
                return result.Kind == OpenUiValueKind.Binding && !bindable ? result.Current! : result;
            case OpenUiValueKind.Node:
                return OpenUiValue.OfNode(EvaluateNode(value.Node!));
            case OpenUiValueKind.Array:
                return OpenUiValue.Array(value.Items.Select(item => Prop(item, bindable)).ToArray());
            case OpenUiValueKind.Object:
                var fields = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
                foreach (var (key, field) in value.Fields) fields[key] = Prop(field, bindable);
                return OpenUiValue.Object(fields);
            default:
                return value;
        }
    }

    /// A component call met inside an expression (a ternary's branch, an @Each template): built and evaluated here.
    private OpenUiValue Component(OpenUiAst node, OpenUiComponentSpec spec)
    {
        _budget.Node();
        var props = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
        foreach (var (key, arg) in node.Named!)
        {
            bool bindable = spec.Bindable.Contains(key);
            if (bindable && arg.Kind == OpenUiAstKind.StateRef)
            {
                props[key] = OpenUiValue.Bind(arg.Name, Eval(arg));
                continue;
            }
            var result = Eval(arg);
            props[key] = result.Kind == OpenUiValueKind.Binding && !bindable ? result.Current! : result;
        }
        return OpenUiValue.OfNode(new OpenUiNode(node.Name, props, null, node.ComponentId, true));
    }

    // Expressions

    private OpenUiValue Eval(OpenUiAst node)
    {
        _budget.Step();
        _budget.Enter();
        try
        {
            return EvalCore(node);
        }
        finally
        {
            _budget.Exit();
        }
    }

    private OpenUiValue EvalCore(OpenUiAst node)
    {
        switch (node.Kind)
        {
            case OpenUiAstKind.String:
                return OpenUiValue.Str(node.Text);
            case OpenUiAstKind.Number:
                return OpenUiValue.Num(node.Number);
            case OpenUiAstKind.Boolean:
                return OpenUiValue.Bool(node.Boolean);
            case OpenUiAstKind.Constant:
                return node.Value!;
            case OpenUiAstKind.StateRef:
                return node.Name == ValueVariable && _value is not null ? _value : GetState(node.Name);
            case OpenUiAstKind.Ref:
            case OpenUiAstKind.RuntimeRef:
                return ResolveRef(node.Name);
            case OpenUiAstKind.Array:
                var items = new List<OpenUiValue>(node.Items.Count);
                foreach (var e in node.Items)
                {
                    // As in a written list: unresolved references and components that give nothing are left out.
                    if (e.Kind == OpenUiAstKind.Placeholder) continue;
                    var v = Eval(e);
                    if (v.IsNull && OpenUiStatement.IsComponentCall(e)) continue;
                    items.Add(v);
                }
                return OpenUiValue.Array(items);
            case OpenUiAstKind.Object:
                var fields = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
                foreach (var (key, entry) in node.Entries)
                {
                    var field = Eval(entry);
                    if (!OpenUiValue.IsForbiddenKey(key)) fields[key] = field;
                }
                return OpenUiValue.Object(fields);
            case OpenUiAstKind.Call:
                return Call(node);
            case OpenUiAstKind.Binary:
                return Binary(node);
            case OpenUiAstKind.Unary:
                var operand = Eval(node.Left!);
                return node.Name == "!" ? OpenUiValue.Bool(!OpenUiCoercion.IsTruthy(operand)) : OpenUiValue.Num(-OpenUiCoercion.ToNumber(operand));
            case OpenUiAstKind.Ternary:
                return OpenUiCoercion.IsTruthy(Eval(node.Left!)) ? Eval(node.Right!) : Eval(node.Other!);
            case OpenUiAstKind.Member:
                return Member(Eval(node.Left!), node.Name);
            case OpenUiAstKind.Index:
                return Index(Eval(node.Left!), Eval(node.Right!));
            case OpenUiAstKind.Assign:
                return OpenUiValue.Bind(node.Name, GetState(node.Name), node.Left);
            default:
                return OpenUiValue.Null;
        }
    }

    private OpenUiValue Binary(OpenUiAst node)
    {
        var left = Eval(node.Left!);
        switch (node.Name)
        {
            case "&&":
                return OpenUiCoercion.IsTruthy(left) ? Eval(node.Right!) : left;
            case "||":
                return OpenUiCoercion.IsTruthy(left) ? left : Eval(node.Right!);
        }
        var right = Eval(node.Right!);
        double Num(OpenUiValue v) => OpenUiCoercion.ToNumber(v);
        switch (node.Name)
        {
            case "+":
                if (left.Kind == OpenUiValueKind.String || right.Kind == OpenUiValueKind.String)
                {
                    // null joins as "", not "null".
                    string a = left.IsNull ? "" : OpenUiCoercion.ToJsString(left);
                    string b = right.IsNull ? "" : OpenUiCoercion.ToJsString(right);
                    OpenUiCoercion.CheckLength(a.Length + b.Length);
                    return OpenUiValue.Str(a + b);
                }
                return OpenUiValue.Num(Num(left) + Num(right));
            case "-":
                return OpenUiValue.Num(Num(left) - Num(right));
            case "*":
                return OpenUiValue.Num(Num(left) * Num(right));
            case "/":
                // The language's choice: dividing by zero gives 0, not Infinity or NaN.
                return OpenUiValue.Num(Num(right) == 0 ? 0 : Num(left) / Num(right));
            case "%":
                return OpenUiValue.Num(Num(right) == 0 ? 0 : Num(left) % Num(right));
            case "==":
                return OpenUiValue.Bool(OpenUiCoercion.LooselyEquals(left, right));
            case "!=":
                return OpenUiValue.Bool(!OpenUiCoercion.LooselyEquals(left, right));
            case ">":
                return OpenUiValue.Bool(Num(left) > Num(right));
            case "<":
                return OpenUiValue.Bool(Num(left) < Num(right));
            case ">=":
                return OpenUiValue.Bool(Num(left) >= Num(right));
            case "<=":
                return OpenUiValue.Bool(Num(left) <= Num(right));
            default:
                return OpenUiValue.Null;
        }
    }

    /// `a.b`: a list plucks the field from every item (`.length` is its length); anything else reads the field.
    private static OpenUiValue Member(OpenUiValue target, string field)
    {
        if (target.IsNull) return OpenUiValue.Null;
        if (target.Kind != OpenUiValueKind.Array) return OpenUiBuiltins.Property(target, field);
        if (field == "length") return OpenUiValue.Num(target.Items.Count);
        return OpenUiValue.Array(target.Items.Select(item => OpenUiBuiltins.Property(item, field)).ToArray());
    }

    /// `a[i]`: a list by number, anything else by the index's text (a string's character by position).
    private static OpenUiValue Index(OpenUiValue target, OpenUiValue index)
    {
        if (target.IsNull || index.IsNull) return OpenUiValue.Null;
        if (target.Kind == OpenUiValueKind.Array)
        {
            double n = OpenUiCoercion.ToNumber(index);
            return n >= 0 && n < target.Items.Count && n == Math.Floor(n) ? target.Items[(int)n] : OpenUiValue.Null;
        }
        string key = OpenUiCoercion.ToJsString(index);
        if (target.Kind == OpenUiValueKind.String && int.TryParse(key, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out int i)
            && i < target.Text!.Length && OpenUiCoercion.NumberToString(i) == key)
        {
            return OpenUiValue.Str(target.Text[i].ToString());
        }
        return OpenUiBuiltins.Property(target, key);
    }

    // Calls

    private OpenUiValue Call(OpenUiAst node)
    {
        var def = _library.Call(node.Name);
        if (def is { Builtin: true })
        {
            if (def.Kind == OpenUiCallKind.Action) return OpenUiValue.Action(Steps(node, def));
            return def.Lazy ? Each(node) : OpenUiBuiltins.Call(node.Name, Args(node, def.Params));
        }
        if (def is { Kind: OpenUiCallKind.Function })
        {
            return _functions.TryGet(node.Name, out var fn) ? CallFunction(node, def, fn) : OpenUiValue.Null;
        }
        if (def is { Kind: OpenUiCallKind.Action }) return OpenUiValue.Action(CustomAction(node, def));
        if (node.Named is not null && _library.Component(node.Name) is { } spec) return Component(node, spec);
        // An unknown component, or Query and Mutation written inline: nothing to render.
        return OpenUiValue.Null;
    }

    /// The arguments evaluated and keyed by param name; the parser named them, an unnamed call is named here.
    private Dictionary<string, OpenUiValue> Args(OpenUiAst node, IReadOnlyList<OpenUiParam> ps)
    {
        var named = node.Named ?? OpenUiMaterializer.NameArgs(node.Items, ps);
        var args = new Dictionary<string, OpenUiValue>(StringComparer.Ordinal);
        foreach (var (key, arg) in named) args[key] = Eval(arg);
        return args;
    }

    /// A library function's or action's arguments in params order. An explicit null for an optional param is left
    /// out, so its default applies.
    private OrderedDictionary<string, OpenUiValue> CallArgs(OpenUiAst node, OpenUiCallDef def)
    {
        var evaluated = Args(node, def.Params);
        var args = new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal);
        foreach (var p in def.Params)
        {
            if (evaluated.TryGetValue(p.Name, out var v) && !(v.IsNull && !p.Required)) args[p.Name] = v;
        }
        return args;
    }

    /// A required argument that is absent or null with no default: the call quietly gives nothing.
    private static bool MissesRequired(OrderedDictionary<string, OpenUiValue> args, OpenUiCallDef def) =>
        def.Params.Any(p => p.Required && !p.HasDefault && (!args.TryGetValue(p.Name, out var v) || v.IsNull));

    /// Checks a value against a schema and reports each violation. Strict: any violation makes it invalid (null),
    /// even where a default could step in.
    private OpenUiValue? Check(OpenUiValue value, System.Text.Json.Nodes.JsonNode? schema, OpenUiAst call, string path, bool strict)
    {
        var issues = new OpenUiIssues(null, false);
        var checkedValue = OpenUiSchema.Validate(value, schema, call.Name, path, issues);
        foreach (var e in issues.Errors) Report($"@{call.Name}: {e.Message}", call.WrittenIn);
        return strict && issues.Errors.Count > 0 ? null : checkedValue;
    }

    private OpenUiValue CallFunction(OpenUiAst node, OpenUiCallDef def, Func<IReadOnlyDictionary<string, OpenUiValue>, OpenUiValue> fn)
    {
        var raw = CallArgs(node, def);
        if (MissesRequired(raw, def)) return OpenUiValue.Null;
        if (Check(OpenUiValue.Object(raw), def.ParamsSchema, node, "", false) is not { } args) return OpenUiValue.Null;
        OpenUiValue result;
        try
        {
            result = fn(args.Fields);
        }
        catch (Exception e) when (e is not OpenUiLimitException)
        {
            Report($"@{node.Name} threw: {e.Message}", node.WrittenIn);
            return OpenUiValue.Null;
        }
        if (def.Returns is null) return result;
        return Check(result, def.Returns, node, "/returns", false) ?? OpenUiValue.Null;
    }

    /// A custom action is a plan of one step; any invalid argument gives an empty plan, even an optional one with a
    /// default, so an action never runs with a value the model did not write.
    private IReadOnlyList<OpenUiActionStep> CustomAction(OpenUiAst node, OpenUiCallDef def)
    {
        var args = CallArgs(node, def);
        if (MissesRequired(args, def)) return [];
        if (Check(OpenUiValue.Object(args), def.ParamsSchema, node, "", true) is not { } checkedArgs) return [];
        return [new OpenUiActionStep { Kind = OpenUiActionStepKind.Custom, Name = node.Name, Params = checkedArgs.Fields }];
    }

    /// A step call is a plan of one step, an invalid step an empty plan; Action([...]) joins the plans in its list.
    private IReadOnlyList<OpenUiActionStep> Steps(OpenUiAst node, OpenUiCallDef def)
    {
        var args = node.Items;
        switch (node.Name)
        {
            case OpenUiBuiltins.ActionCall:
                var list = args.Count > 0 ? Eval(args[0]) : OpenUiValue.EmptyArray;
                return list.Kind == OpenUiValueKind.Array ? list.Items.SelectMany(v => v.Steps).ToArray() : [];
            case OpenUiBuiltins.Run:
                return args.Count > 0 && args[0].Kind == OpenUiAstKind.RuntimeRef
                    ? [new OpenUiActionStep { Kind = OpenUiActionStepKind.Run, Name = args[0].Name, IsMutation = args[0].IsMutation }]
                    : [];
            case OpenUiBuiltins.Set:
                // The value is evaluated when the step runs; an @Each loop variable was already put in its place.
                return args.Count >= 2 && args[0].Kind == OpenUiAstKind.StateRef
                    ? [new OpenUiActionStep { Kind = OpenUiActionStepKind.Set, Target = args[0].Name, Value = args[1] }]
                    : [];
            case OpenUiBuiltins.Reset:
                var targets = args.Where(a => a.Kind == OpenUiAstKind.StateRef).Select(a => a.Name).ToArray();
                return targets.Length > 0 ? [new OpenUiActionStep { Kind = OpenUiActionStepKind.Reset, Targets = targets }] : [];
            case OpenUiBuiltins.ToAssistant:
                var a = Args(node, def.Params);
                var message = a.GetValueOrDefault("message") ?? OpenUiValue.Null;
                var context = a.GetValueOrDefault("context") ?? OpenUiValue.Null;
                return [new OpenUiActionStep
                {
                    Kind = OpenUiActionStepKind.ToAssistant,
                    Message = message.IsNull ? "" : OpenUiCoercion.ToJsString(message),
                    // The context may be any value and passes through unchanged; null means none.
                    Context = context.IsNull ? null : context,
                }];
            case OpenUiBuiltins.OpenUrl:
                var url = Args(node, def.Params).GetValueOrDefault("url") ?? OpenUiValue.Null;
                return [new OpenUiActionStep { Kind = OpenUiActionStepKind.OpenUrl, Url = url.IsNull ? "" : OpenUiCoercion.ToJsString(url) }];
            default:
                return [];
        }
    }

    /// @Each(list, item, template): the template once per item, with the loop variable replaced by the item's
    /// value first, so an action step in the template keeps the item it was made for.
    private OpenUiValue Each(OpenUiAst node)
    {
        if (node.Items.Count < 3) return OpenUiValue.EmptyArray;
        var list = Eval(node.Items[0]);
        if (list.Kind != OpenUiValueKind.Array || OpenUiMaterializer.EachVariable(node.Items[1]) is not { } variable) return OpenUiValue.EmptyArray;
        if (list.Items.Count > OpenUiLimits.MaxEachItems)
        {
            throw new OpenUiLimitException(OpenUiErrorCodes.SizeLimit,
                "@Each expands to more than " + OpenUiLimits.MaxEachItems.ToString(System.Globalization.CultureInfo.InvariantCulture) + " items");
        }
        var results = new OpenUiValue[list.Items.Count];
        for (int i = 0; i < results.Length; i++) results[i] = Eval(Substitute(node.Items[2], variable, list.Items[i]));
        return OpenUiValue.Array(results);
    }

    /// The template with every reference to the loop variable replaced by the item. A nested @Each that declares the
    /// same name shadows it, so its template is left alone.
    private OpenUiAst Substitute(OpenUiAst node, string variable, OpenUiValue item)
    {
        _budget.Step();
        if (node.Kind == OpenUiAstKind.Ref) return node.Name == variable ? OpenUiAst.Constant(item) : node;
        bool shadows = node.Kind == OpenUiAstKind.Call && node.Name == OpenUiBuiltins.Each && node.Items.Count >= 3
            && OpenUiMaterializer.EachVariable(node.Items[1]) == variable;
        OpenUiAst Sub(OpenUiAst n) => Substitute(n, variable, item);
        var items = shadows ? node.Items.Select((n, i) => i == 0 ? Sub(n) : n).ToArray() : node.Items.Select(Sub).ToArray();
        return node with
        {
            Items = items,
            Entries = node.Entries.Select(e => new KeyValuePair<string, OpenUiAst>(e.Key, Sub(e.Value))).ToArray(),
            Left = node.Left is null ? null : Sub(node.Left),
            Right = node.Right is null ? null : Sub(node.Right),
            Other = node.Other is null ? null : Sub(node.Other),
            Named = node.Named?.ToDictionary(kv => kv.Key, kv => SameArgument(node.Items, items, kv.Value) ?? Sub(kv.Value), StringComparer.Ordinal),
        };
    }

    /// A named argument is one of the call's positional arguments (or a checked literal): reuse the item already
    /// substituted, so nested calls are not walked twice per level.
    private static OpenUiAst? SameArgument(IReadOnlyList<OpenUiAst> before, OpenUiAst[] after, OpenUiAst arg)
    {
        for (int i = 0; i < before.Count; i++)
        {
            if (ReferenceEquals(before[i], arg)) return after[i];
        }
        return null;
    }
}
