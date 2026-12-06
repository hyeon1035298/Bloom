using System;

namespace Bloom.Lab;

/// A step of the headless browser service that failed: no browser, not ready, gone, a page that threw or would not finish.
internal sealed class BrowserException : Exception
{
    public BrowserException(string message) : base(message)
    {
    }
}
