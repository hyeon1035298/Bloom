using System;
using Bloom.Board.App;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// The site a card came from, as its link mark names it.
internal static class BoardSourceHost
{
    /// Null when the card has no link.
    public static string? Of(BoardDoc doc, string itemId)
    {
        string? url = BoardMcpBackend.SourceUrlOf(doc, itemId);
        if (string.IsNullOrWhiteSpace(url)) return null;
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri) || uri.Host.Length == 0) return Tr("출처", "Source");
        return uri.Host.StartsWith("www.", StringComparison.OrdinalIgnoreCase) ? uri.Host[4..] : uri.Host;
    }
}
