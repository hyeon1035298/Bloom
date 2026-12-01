using Bloom.Core;
using Bloom.Search;

namespace Bloom.Browser;

/// One bookmark: its name, its address, the folders it is in below the bookmark bar or other bookmarks ("업무 › 회의") and the browser it came from.
internal sealed record Bookmark(string Title, string Url, string Folder, string From)
{
    public MatchTarget Match { get; } = new(Title, Quicklinks.HostOf(Url) is { } h ? new[] { h } : null);
}
