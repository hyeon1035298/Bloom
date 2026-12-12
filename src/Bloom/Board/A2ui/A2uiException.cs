using System;

namespace Bloom.Board.A2ui;

/// Carries an A2uiError from the code that found it to the place that reports it (a batch, a tree, a write).
internal sealed class A2uiException(A2uiError error) : Exception(error.Message)
{
    public A2uiError Error { get; } = error;

    public A2uiException(A2uiErrorKind kind, string message, string? path = null)
        : this(new A2uiError(kind, message, Path: path))
    {
    }
}
