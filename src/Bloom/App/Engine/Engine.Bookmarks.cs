using System.Collections.Generic;
using System.Linq;
using Bloom.Browser;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// 브라우저 북마크 in the root list: the best few for the typed line, where 검색 결과 순서 puts them.
internal sealed partial class Engine
{
    private const int BookmarksShown = 5;

    private Section? RootBookmarks(Query q)
    {
        if (q.Lower.Length < 2) return null; // one letter matches half of anyone's bookmarks
        var found = Score(Bookmarks.All(), b => b.Match, q, b => Usage.Boost("bm:" + b.Url)).Take(BookmarksShown).ToList();
        if (found.Count == 0) return null;
        var s = new Section(Tr("북마크", "Bookmarks")) { OrderKey = ResultOrder.Bookmarks };
        foreach (var b in found) s.Items.Add(FromBookmark(b));
        return s;
    }

    public ResultItem FromBookmark(Bookmark b)
    {
        string id = "bm:" + b.Url;
        string? host = Quicklinks.HostOf(b.Url);
        var item = new ResultItem
        {
            Id = id,
            Kind = ItemKind.Url,
            Title = b.Title,
            Subtitle = b.Folder.Length > 0 ? $"{host}, {b.Folder}" : host,
            Accessory = b.From,
            Icon = BookmarkIcons.For(b.Url) is { } site ? IconSpec.Thumb(site) : IconSpec.Of(G.Bookmark), // the browser's own icon or a kept one: never asks a bookmark's site
            Data = b,
            PrimaryLabel = Tr("열기", "Open"),
            Run = () =>
            {
                Usage.Touch(id);
                Web.Open(b.Url);
            },
        };
        item.MoreActions = () => LinkActions(b.Url, id);
        return item;
    }
}
