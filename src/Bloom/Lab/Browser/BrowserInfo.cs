namespace Bloom.Lab;

/// A Chromium browser found on this PC: its name as people know it ("Microsoft Edge", "Google Chrome", ...) and its exe.
internal sealed record BrowserInfo(string Name, string Path);
