namespace Bloom.Board.OpenUi;

/// Size limits for live card programs on a board. A program, a patch or a guest's state write past any of these is
/// refused with size-limit or depth-limit, so a card never renders half of what was sent. The web viewer's core
/// (62-openui-core.js) holds the same numbers.
internal static class OpenUiLimits
{
    /// The OpenUI Lang version the cores follow (spec/language.md; the fixtures are third_party/OpenUI/fixtures/1.0).
    public const string LanguageVersion = "1.0";

    /// UTF-8 size of a card's program text, after a patch is merged.
    public const int MaxProgramBytes = 64 * 1024;

    /// Statements in one program.
    public const int MaxStatements = 400;

    /// Nesting of brackets and expressions the parser follows; deeper text is refused before the stack could run out.
    public const int MaxExpressionDepth = 32;

    /// Component nodes one evaluation may build. A statement referenced twice at every level doubles the tree, so this
    /// and the step budget stop a program that would grow exponentially.
    public const int MaxNodes = 600;

    /// Evaluation steps for one render.
    public const int MaxEvaluationSteps = 20_000;

    /// Items one @Each expands to.
    public const int MaxEachItems = 200;

    /// UTF-8 size of a card's stored state (the same limit live cards' data had before).
    public const int MaxStateBytes = 64 * 1024;

    /// Nesting of objects and arrays inside the stored state.
    public const int MaxStateDepth = 32;

    /// Characters in one string value.
    public const int MaxStringLength = 8000;

    /// Characters in a pattern rule's regular expression.
    public const int MaxPatternLength = 256;
}
