using System;

namespace Bloom.Lab;

/// A step of a 스타일 따기 run that ended it, with the words the user is shown (the AI's error, an unreadable file).
internal sealed class TasteException : Exception
{
    public TasteException(string message) : base(message)
    {
    }
}
