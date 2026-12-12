using System;
using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// One component instance. In a session's Root every prop is evaluated: data values, child nodes, action plans, and
/// bindings ({ variable, current value }) for bindable props given a $variable. An adapter draws these and never
/// evaluates an expression itself; a click goes back through OpenUiSession.Trigger with the node.
internal sealed class OpenUiNode
{
    public OpenUiNode(string type, OrderedDictionary<string, OpenUiValue> props, string? statementId, string? componentId, bool evaluated)
    {
        Type = type;
        _props = props;
        StatementId = statementId;
        ComponentId = componentId;
        IsEvaluated = evaluated;
    }

    /// The component name ("Stack", "Button").
    public string Type { get; }

    /// The statement this node is the value of (`save` for `save = Button(...)`), or null for an inline call.
    public string? StatementId { get; private set; }

    /// A stable name for where the call was written: its statement's name for a statement's own call, `name.n` for
    /// the nth inline call inside it.
    public string? ComponentId { get; }

    /// The props in the library's positional order; a prop given no argument is absent.
    public IReadOnlyDictionary<string, OpenUiValue> Props => _props;

    /// The name of the nearest enclosing form (a component the library's traits mark as a form), or null.
    public string? FormName { get; internal set; }

    /// False for a node the parser made, whose props may still hold expressions.
    internal bool IsEvaluated { get; }

    private readonly OrderedDictionary<string, OpenUiValue> _props;

    /// A prop's value; Null when absent.
    public OpenUiValue Prop(string name) => _props.TryGetValue(name, out var value) ? value : OpenUiValue.Null;

    /// The child nodes held directly in the props (single nodes, and nodes inside arrays and objects), in prop order.
    public IEnumerable<OpenUiNode> Children()
    {
        foreach (var value in _props.Values)
        {
            foreach (var child in NodesIn(value)) yield return child;
        }
    }

    /// The nodes a value holds, looking through arrays and objects but not into other nodes.
    public static IEnumerable<OpenUiNode> NodesIn(OpenUiValue value)
    {
        switch (value.Kind)
        {
            case OpenUiValueKind.Node:
                yield return value.Node!;
                break;
            case OpenUiValueKind.Array:
                foreach (var item in value.Items)
                {
                    foreach (var node in NodesIn(item)) yield return node;
                }
                break;
            case OpenUiValueKind.Object:
                foreach (var field in value.Fields.Values)
                {
                    foreach (var node in NodesIn(field)) yield return node;
                }
                break;
        }
    }

    /// The node named after its statement. The parser names a node it has just built in place; a node that already
    /// carries another statement's name (an alias `b = a` reaches a shared node under a second name) is copied.
    internal OpenUiNode WithStatementId(string id)
    {
        if (StatementId is null || StatementId == id)
        {
            StatementId = id;
            return this;
        }
        return new OpenUiNode(Type, _props, id, ComponentId, IsEvaluated);
    }
}
