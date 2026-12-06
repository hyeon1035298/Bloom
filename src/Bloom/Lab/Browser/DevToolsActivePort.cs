using System;
using System.Globalization;

namespace Bloom.Lab;

/// The `DevToolsActivePort` file a Chromium browser writes into its profile when started with
/// `--remote-debugging-port=0`: the port it picked on the first line, the browser's WebSocket path on the second.
internal static class DevToolsActivePort
{
    private const string BrowserPathStart = "/devtools/browser/";

    /// The port and path, or null while the file is not complete or is not one of Chromium's.
    public static (int Port, string Path)? Parse(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string[] lines = text.Split('\n', StringSplitOptions.TrimEntries);
        if (lines.Length < 2) return null;
        if (!int.TryParse(lines[0], NumberStyles.None, CultureInfo.InvariantCulture, out int port) || port is < 1 or > 65535) return null;
        return lines[1].StartsWith(BrowserPathStart, StringComparison.Ordinal) && lines[1].Length > BrowserPathStart.Length ? (port, lines[1]) : null;
    }
}
