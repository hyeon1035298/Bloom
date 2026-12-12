using System.Collections.Generic;

namespace Bloom.Board.OpenUi;

/// One expression node. Nodes never change; the parser's later passes copy with `with`.
/// Children by kind: Binary uses Left and Right; Unary, Member and Assign use Left; Index uses Left (the object) and
/// Right (the index); Ternary uses Left (the condition), Right (then) and Other (else).
internal sealed record OpenUiAst(OpenUiAstKind Kind)
{
    /// Call: the callee. Ref, Placeholder, StateRef, RuntimeRef: the name. Member: the field. Assign: the $variable.
    /// Binary and Unary: the operator.
    public string Name { get; init; } = "";

    /// String: the text.
    public string Text { get; init; } = "";

    public double Number { get; init; }

    public bool Boolean { get; init; }

    /// Call: the arguments. Array: the elements.
    public IReadOnlyList<OpenUiAst> Items { get; init; } = [];

    /// Object: the entries in written order.
    public IReadOnlyList<KeyValuePair<string, OpenUiAst>> Entries { get; init; } = [];

    public OpenUiAst? Left { get; init; }

    public OpenUiAst? Right { get; init; }

    public OpenUiAst? Other { get; init; }

    /// Call to a component: the arguments keyed by prop name (set by the parser's materialize pass). Call to a library
    /// function or action: the arguments keyed by param name.
    public IReadOnlyDictionary<string, OpenUiAst>? Named { get; init; }

    /// Call written with `@` whose name is not a built-in or a built-in action.
    public bool IsFunction { get; init; }

    /// Call to a component: its statement's name, or `name.n` for the nth inline call inside it.
    public string? ComponentId { get; init; }

    /// Call to a library function or action: the statement it is written in, which a runtime error from its
    /// arguments names (a component written inline in another statement would name that one instead).
    public string? WrittenIn { get; init; }

    /// RuntimeRef: true for a mutation, false for a query.
    public bool IsMutation { get; init; }

    /// Constant: the value.
    public OpenUiValue? Value { get; init; }

    public static readonly OpenUiAst NullLiteral = new(OpenUiAstKind.Null);

    public static OpenUiAst Str(string text) => new(OpenUiAstKind.String) { Text = text };

    public static OpenUiAst Num(double number) => new(OpenUiAstKind.Number) { Number = number };

    public static OpenUiAst Bool(bool value) => new(OpenUiAstKind.Boolean) { Boolean = value };

    public static OpenUiAst Ref(string name) => new(OpenUiAstKind.Ref) { Name = name };

    public static OpenUiAst Placeholder(string name) => new(OpenUiAstKind.Placeholder) { Name = name };

    public static OpenUiAst State(string name) => new(OpenUiAstKind.StateRef) { Name = name };

    public static OpenUiAst Call(string name, IReadOnlyList<OpenUiAst> args) => new(OpenUiAstKind.Call) { Name = name, Items = args };

    public static OpenUiAst Constant(OpenUiValue value) => new(OpenUiAstKind.Constant) { Value = value };

    /// Every node of the tree, depth first, the node itself first.
    public IEnumerable<OpenUiAst> Walk()
    {
        var stack = new Stack<OpenUiAst>();
        stack.Push(this);
        while (stack.Count > 0)
        {
            var node = stack.Pop();
            yield return node;
            if (node.Other is not null) stack.Push(node.Other);
            if (node.Right is not null) stack.Push(node.Right);
            if (node.Left is not null) stack.Push(node.Left);
            for (int i = node.Entries.Count - 1; i >= 0; i--) stack.Push(node.Entries[i].Value);
            for (int i = node.Items.Count - 1; i >= 0; i--) stack.Push(node.Items[i]);
        }
    }
}
