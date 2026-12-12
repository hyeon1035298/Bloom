using System;
using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// One value of OpenUI Lang. Values never change once made; arrays and objects share their items, so a value read
/// twice costs nothing. Object keys keep the order they were written in.
internal sealed class OpenUiValue
{
    public static readonly OpenUiValue Null = new(OpenUiValueKind.Null);
    public static readonly OpenUiValue True = new(OpenUiValueKind.Boolean) { Boolean = true };
    public static readonly OpenUiValue False = new(OpenUiValueKind.Boolean);
    public static readonly OpenUiValue Zero = new(OpenUiValueKind.Number);
    public static readonly OpenUiValue EmptyString = new(OpenUiValueKind.String) { Text = "" };
    public static readonly OpenUiValue EmptyArray = new(OpenUiValueKind.Array) { Items = [] };
    public static readonly OpenUiValue EmptyAction = new(OpenUiValueKind.Action) { Steps = [] };

    private static readonly OrderedDictionary<string, OpenUiValue> NoFields = new(StringComparer.Ordinal);

    private OpenUiValue(OpenUiValueKind kind) => Kind = kind;

    public OpenUiValueKind Kind { get; }

    public bool Boolean { get; private init; }

    public double Number { get; private init; }

    /// The string of a String value; null for other kinds.
    public string? Text { get; private init; }

    /// The items of an Array value; empty for other kinds.
    public IReadOnlyList<OpenUiValue> Items { get; private init; } = [];

    /// The fields of an Object value, in written order; empty for other kinds.
    public IReadOnlyDictionary<string, OpenUiValue> Fields => _fields ?? NoFields;

    /// The component instance of a Node value.
    public OpenUiNode? Node { get; private init; }

    /// The steps of an Action value; empty for other kinds.
    public IReadOnlyList<OpenUiActionStep> Steps { get; private init; } = [];

    /// The $variable of a Binding value.
    public string? Target { get; private init; }

    /// The current value of a Binding's variable.
    public OpenUiValue? Current { get; private init; }

    /// The expression of an Expression value, or the write expression of a Binding made by `$name = expr`.
    public OpenUiAst? Expression { get; private init; }

    private OrderedDictionary<string, OpenUiValue>? _fields;

    public bool IsNull => Kind == OpenUiValueKind.Null;

    public static OpenUiValue Bool(bool value) => value ? True : False;

    public static OpenUiValue Num(double value) => value == 0 && !double.IsNegative(value) ? Zero : new(OpenUiValueKind.Number) { Number = value };

    public static OpenUiValue Str(string value) => value.Length == 0 ? EmptyString : new(OpenUiValueKind.String) { Text = value };

    public static OpenUiValue Array(IReadOnlyList<OpenUiValue> items) => items.Count == 0 ? EmptyArray : new(OpenUiValueKind.Array) { Items = items };

    /// An object over the given fields; the dictionary is taken over and must not change afterwards.
    public static OpenUiValue Object(OrderedDictionary<string, OpenUiValue> fields) => new(OpenUiValueKind.Object) { _fields = fields };

    /// A key an object never keeps, in either core: the names JavaScript reads through an object's prototype chain.
    /// Bloom drops them from object literals and state objects (a deliberate difference from the language's
    /// section 1.5), so reading one gives null.
    public static bool IsForbiddenKey(string key) => key is "__proto__" or "constructor" or "prototype";

    public static OpenUiValue OfNode(OpenUiNode node) => new(OpenUiValueKind.Node) { Node = node };

    public static OpenUiValue Action(IReadOnlyList<OpenUiActionStep> steps) => steps.Count == 0 ? EmptyAction : new(OpenUiValueKind.Action) { Steps = steps };

    public static OpenUiValue Bind(string target, OpenUiValue current, OpenUiAst? write = null) =>
        new(OpenUiValueKind.Binding) { Target = target, Current = current, Expression = write };

    public static OpenUiValue Expr(OpenUiAst expression) => new(OpenUiValueKind.Expression) { Expression = expression };

    /// The string, or null when this is not a String value.
    public string? AsString() => Kind == OpenUiValueKind.String ? Text : null;

    /// The number, or null when this is not a Number value.
    public double? AsNumber() => Kind == OpenUiValueKind.Number ? Number : null;

    /// A field of an Object value; Null when absent or when this is not an object.
    public OpenUiValue Field(string key) => _fields is not null && _fields.TryGetValue(key, out var value) ? value : Null;

    /// The value as JSON text, for messages and debugging.
    public override string ToString() => OpenUiJson.ToJson(this)?.ToJsonString() ?? "null";
}
