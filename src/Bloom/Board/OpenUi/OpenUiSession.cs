using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace Bloom.Board.OpenUi;

/// One rendered program: its state store, its evaluated tree, and what went wrong. An adapter draws Root, sends the
/// user's input back through SetBinding and SetField, and a press through Trigger; each of those renders again.
/// Nothing here runs a tool: queries read their defaults and mutations fail with tool-not-found when run.
internal sealed class OpenUiSession
{
    private const string FieldValueKey = "value";
    private const string FieldTypeKey = "componentType";
    private const string StatePrefix = "$";
    private const string MutationStatus = "status";
    private const string MutationData = "data";
    private const string MutationError = "error";
    private const string StatusIdle = "idle";
    private const string StatusError = "error";

    private readonly OpenUiFunctions _functions;
    private readonly OpenUiStore _store = new();
    private readonly List<OpenUiError> _stateErrors = [];
    private readonly Dictionary<string, OpenUiValue> _mutationResults = new(StringComparer.Ordinal);
    private readonly Dictionary<string, OpenUiError> _mutationErrors = new(StringComparer.Ordinal);
    private readonly HashSet<string> _resolving = new(StringComparer.Ordinal);
    private List<OpenUiError> _renderErrors = [];

    // The last input's refused write, if any (an action's go to its trigger result).
    private List<OpenUiError> _inputErrors = [];

    private OpenUiSession(OpenUiProgram program, OpenUiFunctions? functions)
    {
        Program = program;
        _functions = functions ?? OpenUiFunctions.Empty;
    }

    public OpenUiProgram Program { get; }

    public OpenUiLibrary Library => Program.Library;

    /// The evaluated tree, or null when nothing renders (no entry, a refused program, a refused render).
    public OpenUiNode? Root { get; private set; }

    /// Parser errors, then state, runtime and mutation errors, as the last render left them.
    public IReadOnlyList<OpenUiError> Errors =>
        [.. Program.Errors, .. _stateErrors, .. _inputErrors, .. _renderErrors, .. _mutationErrors.Values];

    public IReadOnlyList<string> Unresolved => Program.Unresolved;

    public IReadOnlyList<string> Orphans => Program.Orphans;

    public bool Incomplete => Program.Incomplete;

    /// Parses a program and renders it with the host's persisted state (a JSON object as PersistableState wrote it).
    public static OpenUiSession Open(OpenUiLibrary library, string program, JsonObject? persistedState = null, OpenUiFunctions? functions = null) =>
        Open(OpenUiParser.Parse(library, program), persistedState, functions);

    /// Renders a parsed program (the end of a stream, or a merged edit).
    public static OpenUiSession Open(OpenUiProgram program, JsonObject? persistedState = null, OpenUiFunctions? functions = null)
    {
        var session = new OpenUiSession(program, functions);
        session.Initialize(persistedState);
        session.Render();
        return session;
    }

    // State

    /// Declared defaults, then the persisted values over them: `$name` keys are state, other keys form state.
    /// Persisted state past MaxStateBytes or MaxStateDepth is ignored and reported.
    private void Initialize(JsonObject? persisted)
    {
        var restored = new Dictionary<string, OpenUiValue>(StringComparer.Ordinal);
        if (persisted is not null && CheckState(persisted, _stateErrors))
        {
            foreach (var (key, node) in persisted)
            {
                var value = OpenUiJson.FromJson(node);
                if (key.StartsWith(StatePrefix, StringComparison.Ordinal)) restored[key] = value;
                else _store.Set(key, value);
            }
        }
        _store.Initialize(Program.StateDefaults, restored);
    }

    /// Whether a state fits the limits; reports a size-limit or depth-limit error when it does not.
    private static bool CheckState(JsonObject state, List<OpenUiError> errors)
    {
        if (OpenUiJson.Utf8Size(state) > OpenUiLimits.MaxStateBytes)
        {
            errors.Add(new OpenUiError(OpenUiErrorCodes.SourceRuntime, OpenUiErrorCodes.SizeLimit,
                "The state is larger than " + OpenUiLimits.MaxStateBytes.ToString(CultureInfo.InvariantCulture) + " bytes"));
            return false;
        }
        // The state object itself is the first level.
        if (OpenUiJson.Depth(state) > OpenUiLimits.MaxStateDepth + 1)
        {
            errors.Add(new OpenUiError(OpenUiErrorCodes.SourceRuntime, OpenUiErrorCodes.DepthLimit,
                "The state nests deeper than " + OpenUiLimits.MaxStateDepth.ToString(CultureInfo.InvariantCulture) + " levels"));
            return false;
        }
        return true;
    }

    /// A stored value as it is: `$name` state, or a form's fields under the form name.
    public OpenUiValue GetState(string key) => _store.Get(key);

    /// Writes one key when the state stays within its limits; a refused write is reported in errors.
    internal bool Write(string key, OpenUiValue value, bool pristine, List<OpenUiError> errors)
    {
        var next = _store.ToJson();
        next[key] = OpenUiJson.ToJson(value);
        if (!CheckState(next, errors)) return false;
        _store.Set(key, value, pristine);
        return true;
    }

    /// A `$name` read by an expression. A form field's `{ value, componentType }` reads as its value.
    private OpenUiValue ReadState(string key)
    {
        var value = _store.Get(key);
        return value.Kind == OpenUiValueKind.Object && value.Fields.ContainsKey(FieldTypeKey) && value.Fields.ContainsKey(FieldValueKey)
            ? value.Field(FieldValueKey)
            : value;
    }

    /// The user changed a bound input: writes the `$variable`. False when the write is refused.
    public bool SetBinding(string target, OpenUiValue value)
    {
        if (!target.StartsWith(StatePrefix, StringComparison.Ordinal)) return false;
        _inputErrors = [];
        bool written = Write(target, value, false, _inputErrors);
        Render();
        return written;
    }

    /// The user changed an input whose prop holds a binding; a binding written as `$name = expr` stores the
    /// expression's value with `$value` set to the input.
    public bool SetBinding(OpenUiValue binding, OpenUiValue value)
    {
        if (binding.Kind != OpenUiValueKind.Binding) return false;
        if (binding.Expression is null) return SetBinding(binding.Target!, value);
        try
        {
            return SetBinding(binding.Target!, Evaluator(new OpenUiBudget()).EvaluateWrite(binding.Expression, value));
        }
        catch (OpenUiLimitException e)
        {
            _inputErrors = [new OpenUiError(OpenUiErrorCodes.SourceRuntime, e.Code, e.Message)];
            return false;
        }
    }

    /// The user changed an unbound input: stores `{ value, componentType }` under its field name in its form, or at
    /// page level outside a form. False when the write is refused.
    public bool SetField(string? formName, string componentType, string name, OpenUiValue value)
    {
        var field = OpenUiValue.Object(new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal)
        {
            [FieldValueKey] = value,
            [FieldTypeKey] = OpenUiValue.Str(componentType),
        });
        bool written;
        _inputErrors = [];
        if (formName is null)
        {
            written = Write(name, field, false, _inputErrors);
        }
        else
        {
            var form = _store.Get(formName);
            var fields = new OrderedDictionary<string, OpenUiValue>(form.Fields, StringComparer.Ordinal) { [name] = field };
            written = Write(formName, OpenUiValue.Object(fields), false, _inputErrors);
        }
        Render();
        return written;
    }

    /// An input's current value in its form (or at page level); Null when it has none.
    public OpenUiValue GetField(string? formName, string name)
    {
        var field = formName is null ? _store.Get(name) : _store.Get(formName).Field(name);
        return field.Kind == OpenUiValueKind.Object && field.Fields.ContainsKey(FieldValueKey) ? field.Field(FieldValueKey) : field;
    }

    /// The form state an event carries: `{ form: fields }` for a form that has fields, otherwise the whole state.
    internal JsonObject FormPayload(string? formName)
    {
        if (formName is not null && _store.Get(formName) is { Kind: OpenUiValueKind.Object } form)
        {
            return new JsonObject { [formName] = OpenUiJson.ToJson(form) };
        }
        return _store.ToJson();
    }

    /// The state worth storing: every key whose value differs from its declared default (form state included).
    public JsonObject PersistableState()
    {
        var state = new JsonObject();
        foreach (var (key, value) in _store.Values)
        {
            if (Program.StateDefaults.TryGetValue(key, out var fallback) && OpenUiJson.DeepEquals(value, fallback)) continue;
            state[key] = OpenUiJson.ToJson(value);
        }
        return state;
    }

    // Evaluation

    private OpenUiEvaluator Evaluator(OpenUiBudget budget) => new(Library, _functions, budget)
    {
        GetState = ReadState,
        ResolveRef = name => ResolveRef(name, budget),
    };

    /// A query reads its defaults (no tool runs); a mutation reads its result, idle until an action runs it. The
    /// defaults are evaluated within the caller's budget, so queries reading queries cannot multiply the work.
    private OpenUiValue ResolveRef(string name, OpenUiBudget budget)
    {
        if (Program.Mutations.Any(m => m.Id == name))
        {
            return _mutationResults.GetValueOrDefault(name) ?? MutationResult(StatusIdle, OpenUiValue.Null);
        }
        var query = Program.Queries.FirstOrDefault(q => q.Id == name);
        // A query whose defaults read the query itself reads null there.
        if (query?.Defaults is null || !_resolving.Add(name)) return OpenUiValue.Null;
        try
        {
            return Evaluator(budget).Evaluate(query.Defaults);
        }
        finally
        {
            _resolving.Remove(name);
        }
    }

    private static OpenUiValue MutationResult(string status, OpenUiValue error) =>
        OpenUiValue.Object(new OrderedDictionary<string, OpenUiValue>(StringComparer.Ordinal)
        {
            [MutationStatus] = OpenUiValue.Str(status),
            [MutationData] = OpenUiValue.Null,
            [MutationError] = error,
        });

    /// Evaluates an expression against the current state (an @Set value when its step runs).
    public OpenUiValue EvaluateValue(OpenUiAst expression) => Evaluator(new OpenUiBudget()).Evaluate(expression);

    /// Evaluates the tree again with the current state. A limit refuses the render: nothing shows, and the error
    /// says why.
    private void Render()
    {
        Root = null;
        _renderErrors = [];
        if (Program.Refused) return;
        var evaluator = Evaluator(new OpenUiBudget());
        try
        {
            if (Program.Root is not null)
            {
                Root = evaluator.EvaluateNode(Program.Root);
            }
            else if (Program.RootExpression is not null)
            {
                var value = evaluator.Evaluate(Program.RootExpression);
                if (value.Kind == OpenUiValueKind.Node) Root = value.Node;
                else evaluator.Errors.Add(new OpenUiError(OpenUiErrorCodes.SourceRuntime, OpenUiErrorCodes.NoRoot,
                    "root does not evaluate to a component", Program.EntryId));
            }
            if (Root is not null) AssignForms(Root, null);
            _renderErrors = evaluator.Errors;
        }
        catch (OpenUiLimitException e)
        {
            Root = null;
            _renderErrors = [new OpenUiError(OpenUiErrorCodes.SourceRuntime, e.Code, e.Message)];
        }
    }

    /// Gives every node the name of its nearest enclosing form. A form's own node belongs to the form around it.
    private void AssignForms(OpenUiNode node, string? formName)
    {
        node.FormName = formName;
        string? inner = formName;
        if (Library.Traits.Forms.TryGetValue(node.Type, out string? prop) && node.Prop(prop).AsString() is { } name) inner = name;
        foreach (var child in node.Children()) AssignForms(child, inner);
    }

    // Actions

    /// The user pressed a component: runs the action plan in its action prop (or the named prop). A pressable
    /// component with no action sends its label to the assistant when its library says so. Renders again after.
    public OpenUiTriggerResult Trigger(OpenUiNode node, string? actionProp = null)
    {
        Library.Traits.Actions.TryGetValue(node.Type, out var trait);
        string? prop = actionProp ?? trait?.ActionProp;
        var action = prop is null ? OpenUiValue.Null : node.Prop(prop);
        OpenUiTriggerResult result;
        if (action.Kind == OpenUiValueKind.Action)
        {
            try
            {
                result = OpenUiActions.Run(this, action.Steps, node.FormName);
            }
            catch (OpenUiLimitException e)
            {
                // A step's value went past a limit: the steps before it stand, the rest do not run.
                result = new OpenUiTriggerResult([], [], [new OpenUiError(OpenUiErrorCodes.SourceRuntime, e.Code, e.Message)]);
            }
        }
        else if (action.IsNull && actionProp is null && trait is { DefaultToAssistant: true })
        {
            var label = node.Prop(trait.LabelProp);
            result = OpenUiActions.Default(this, label.IsNull ? "" : OpenUiCoercion.ToJsString(label), node.FormName);
        }
        else
        {
            // Data in an action prop (a plain list of plans, an object) is not an action.
            result = new OpenUiTriggerResult([], [], []);
        }
        Render();
        return result;
    }

    /// @Run of a mutation: no tool reaches a card, so it fails with tool-not-found and its result holds the error.
    internal bool RunMutation(string id, List<OpenUiError> errors)
    {
        var mutation = Program.Mutations.FirstOrDefault(m => m.Id == id);
        if (mutation is null) return false;
        var tool = mutation.Tool is null ? OpenUiValue.Null : EvaluateValue(mutation.Tool);
        string toolName = tool.IsNull ? "" : OpenUiCoercion.ToJsString(tool);
        string message = $"Mutation tool \"{toolName}\" not found";
        var error = new OpenUiError(OpenUiErrorCodes.SourceMutation, OpenUiErrorCodes.ToolNotFound, message, id, OpenUiBuiltins.MutationCall,
            ToolName: toolName);
        _mutationResults[id] = MutationResult(StatusError, OpenUiValue.Str(message));
        _mutationErrors[id] = error;
        errors.Add(error);
        return false;
    }

    /// Checks every input in a form (null: the page-level inputs) against its rules. The failing fields by name, with
    /// the first failing rule's message; empty when the form may submit.
    public IReadOnlyDictionary<string, string> ValidateForm(string? formName)
    {
        var failures = new Dictionary<string, string>(StringComparer.Ordinal);
        if (Root is null) return failures;
        var stack = new Stack<OpenUiNode>();
        stack.Push(Root);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            foreach (var child in node.Children()) stack.Push(child);
            if (node.FormName != formName || !Library.Traits.Fields.TryGetValue(node.Type, out var trait)) continue;
            var nameValue = node.Prop(trait.NameProp);
            if (nameValue.IsNull) continue;
            string name = OpenUiCoercion.ToJsString(nameValue);
            var bound = node.Prop(trait.ValueProp);
            var value = bound.Kind == OpenUiValueKind.Binding ? bound.Current! : GetField(formName, name);
            if (OpenUiRules.Validate(value, node.Prop(trait.RulesProp)) is { } message) failures[name] = message;
        }
        return failures;
    }
}
