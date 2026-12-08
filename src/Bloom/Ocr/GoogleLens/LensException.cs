using System;

namespace Bloom.Ocr.GoogleLens;

/// Google Lens could not be used for a reading: no answer, a refusal, or an answer Bloom can't read. The message is for
/// the log (an HTTP status or what was wrong in the answer), never shown as it is.
internal sealed class LensException : Exception
{
    public LensException(string message) : base(message) { }

    public LensException(string message, Exception inner) : base(message, inner) { }
}
