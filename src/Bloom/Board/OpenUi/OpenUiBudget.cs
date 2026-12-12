using System.Globalization;

namespace Bloom.Board.OpenUi;

/// The work one parse or one render may do. A statement referenced twice at every level doubles the tree, so a few
/// lines could otherwise grow exponentially: the step and node counts stop that, and the nesting count keeps every
/// recursion (references inside references, expressions inside expressions) well inside the thread's stack.
internal sealed class OpenUiBudget
{
    /// Recursion levels of materializing and evaluating together. Each nested reference, call or operator takes one;
    /// a program within MaxExpressionDepth per statement and a reasonable reference chain stays far below it.
    private const int MaxNesting = 512;

    private int _steps;
    private int _nodes;
    private int _nesting;

    /// One evaluation or materialization step.
    public void Step()
    {
        if (++_steps > OpenUiLimits.MaxEvaluationSteps)
        {
            throw new OpenUiLimitException(OpenUiErrorCodes.SizeLimit,
                "The program needs more than " + OpenUiLimits.MaxEvaluationSteps.ToString(CultureInfo.InvariantCulture) + " evaluation steps");
        }
    }

    /// One component node built.
    public void Node()
    {
        if (++_nodes > OpenUiLimits.MaxNodes)
        {
            throw new OpenUiLimitException(OpenUiErrorCodes.SizeLimit,
                "The program renders more than " + OpenUiLimits.MaxNodes.ToString(CultureInfo.InvariantCulture) + " components");
        }
    }

    /// Enters one recursion level; pair with Exit in a finally.
    public void Enter()
    {
        if (++_nesting > MaxNesting)
        {
            throw new OpenUiLimitException(OpenUiErrorCodes.DepthLimit, "The program nests references and expressions too deeply");
        }
    }

    public void Exit() => _nesting--;
}
