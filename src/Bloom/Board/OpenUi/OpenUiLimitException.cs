using System;

namespace Bloom.Board.OpenUi;

/// Thrown when a program, a value or an evaluation passes a limit in OpenUiLimits. The parser and the session catch it
/// and refuse the whole program or render with its code (size-limit or depth-limit), so a card never shows half of
/// what was sent.
internal sealed class OpenUiLimitException : Exception
{
    public OpenUiLimitException(string code, string message) : base(message) => Code = code;

    public OpenUiLimitException()
    {
        Code = OpenUiErrorCodes.SizeLimit;
    }

    public OpenUiLimitException(string message) : base(message)
    {
        Code = OpenUiErrorCodes.SizeLimit;
    }

    public OpenUiLimitException(string message, Exception inner) : base(message, inner)
    {
        Code = OpenUiErrorCodes.SizeLimit;
    }

    /// OpenUiErrorCodes.SizeLimit or OpenUiErrorCodes.DepthLimit.
    public string Code { get; }

    public OpenUiError ToError(string? statementId = null) => OpenUiError.Limit(Code, Message, statementId);
}
