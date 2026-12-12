using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace Bloom.Board.A2ui;

/// One component to draw, with everything resolved: an adapter reads these and never evaluates a binding itself.
/// Inside a list template a node is one copy per item: its Id is the component id plus "_<index>" per enclosing
/// template, and DataScope is the item's data path.
internal sealed class A2uiNode
{
    public required string Id { get; init; }

    public required string ComponentId { get; init; }

    /// The component type ("Text", "Button", "Progress").
    public required string Type { get; init; }

    public required string CatalogId { get; init; }

    /// The resolved properties, without children, child slots and the action: a DynamicString is a string, a
    /// DynamicNumber a number or null, a DynamicBoolean a boolean, a DynamicStringList a list of strings.
    public JsonObject Props { get; init; } = [];

    /// The nodes of a `children` list, templates expanded.
    public IReadOnlyList<A2uiNode> Children { get; init; } = [];

    /// The nodes of single-child properties by property path: "child", "trigger", "content", "tabs/0/child".
    public IReadOnlyDictionary<string, A2uiNode> Slots { get; init; } = new Dictionary<string, A2uiNode>();

    /// For each property bound to the data model (by property path, such as "value"), the absolute data path. An
    /// input writes the user's value there through A2uiSurfaceState.Write.
    public IReadOnlyDictionary<string, string> Bindings { get; init; } = new Dictionary<string, string>();

    /// What pressing the control does (a Button's action; a ColorSwatch copies its hex code).
    public A2uiNodeAction? Action { get; init; }

    public A2uiValidation Validation { get; init; } = A2uiValidation.Valid;

    /// The resolved `@accessibility` attributes (label, description, live, hidden), or null.
    public JsonObject? Accessibility { get; init; }

    /// The data path of the list item this node was copied for, or null outside a template.
    public string? DataScope { get; init; }

    /// Why part of the node could not be resolved (a failing function, a refused media URL); the rest still shows.
    public A2uiError? Error { get; init; }

    /// The absolute data path the "value" property is bound to, or null (the input then has nowhere to write).
    public string? ValuePath => Bindings.TryGetValue("value", out var path) ? path : null;
}
