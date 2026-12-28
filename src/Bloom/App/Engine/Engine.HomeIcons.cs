using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The home's rows of icons (Ui\Controls\FavStrip.cs): the most opened apps, and the favorites and them as one.
internal sealed partial class Engine
{
    /// 자주 여는 앱: as many as `count` of the apps on this PC, without the favorites (those in a folder too) and without
    /// what is hidden from the search. No app is known before the first scan is done: the day's order waits for it.
    private Section MostOpenedBlock(int count)
    {
        var block = new Section(Home.Name(Home.MostUsedKey)) { Strip = true };
        var apps = Apps.Apps;
        if (apps.Count == 0) return block;
        var favorites = Favorites.All().Select(e => e.Id).ToHashSet();
        var ids = apps.Select(a => a.Id).Where(id => !favorites.Contains(id) && !HiddenResults.Has(id));
        foreach (string id in Usage.MostOpened(ids, count))
            if (FromId(id) is { } item) block.Items.Add(item);
        return block;
    }

    /// Two rows of icons as one block, the icons of `first` before those of `second`.
    private static Section IconsBlock(Section first, Section second)
    {
        var joined = new Section(first.Title) { Strip = true, StripCut = first.Items.Count };
        joined.Items.AddRange([.. first.Items, .. second.Items]);
        return joined;
    }
}
