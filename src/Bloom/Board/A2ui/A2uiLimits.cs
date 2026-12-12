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
}
