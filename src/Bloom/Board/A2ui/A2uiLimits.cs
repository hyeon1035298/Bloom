namespace Bloom.Board.A2ui;

/// Size limits for A2UI surfaces on a board. An agent's message or a guest's data write past any of
/// these is refused whole, so a card never renders half of what was sent.
internal static class A2uiLimits
{
    /// The A2UI protocol version this renderer speaks; messages carry it as "version".
    public const string ProtocolVersion = "1.0";

    /// Components in one surface.
    public const int MaxComponents = 300;

    /// Nesting of the rendered tree, counting template expansion.
    public const int MaxTreeDepth = 16;

    /// Items a list template expands to.
    public const int MaxTemplateItems = 200;

    /// UTF-8 size of a surface's component list.
    public const int MaxComponentsBytes = 256 * 1024;

    /// UTF-8 size of a surface's data model.
    public const int MaxDataBytes = 64 * 1024;

    /// Nesting of objects and arrays inside a data model.
    public const int MaxDataDepth = 32;

    /// Characters in any one string value.
    public const int MaxStringLength = 8000;

    /// Nesting of function calls inside one bound value.
    public const int MaxExpressionDepth = 16;

    /// Highest list index a data path may write (the protocol's bound): a write past it would pad the list with
    /// thousands of empty slots.
    public const int MaxListIndex = 10000;

    /// UTF-16 length of one formatString template (the protocol's bound).
    public const int MaxTemplateLength = 10000;

    /// Parts one formatString template parses into (the protocol's bound).
    public const int MaxTemplateParts = 1000;

    /// Nesting the formatString parser follows (`${${...}}` and calls inside arguments; the protocol's bound). Evaluating
    /// what it parsed is still held to MaxExpressionDepth.
    public const int MaxTemplateParseDepth = 100;

    /// Code points in a regex pattern (the protocol's safety rule 1).
    public const int MaxRegexPatternLength = 256;

    /// Code points of a value a regex is tested against; a longer value does not match (the protocol's bound).
    public const int MaxRegexValueLength = 4096;

    /// Largest counted repeat in a regex ({n,m}) the dialect parser accepts.
    public const int MaxRegexRepeat = 65535;

    /// Milliseconds one regex match may run before it counts as failed, behind the static safety rules.
    public const int RegexMatchTimeoutMs = 50;

    /// Nodes one resolved tree may hold, counting every template copy: nested templates multiply, and each node is
    /// a control on the canvas.
    public const int MaxTreeNodes = 2000;
}
