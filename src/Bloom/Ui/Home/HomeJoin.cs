using System.Collections.Generic;
using System.Linq;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// Which home blocks are drawn as one where they stand one after another and are as wide: 토큰's numbers, graph and models,
/// and the two rows of icons. Each retains its own position, size and switch in 홈 편집.
internal static class HomeJoin
{
    /// The groups of parts there were while the home had columns.
    public const string FadersGroup = "system.faders", KeysGroup = "system.keys";

    /// Those that go with block `key`, by the key of the first of them; null for a block always drawn by itself.
    public static string? Group(string? key) => key switch
    {
        not null when Home.Separate(key) => null,
        TokenViews.Summary or TokenViews.Chart or TokenViews.Models => TokenViews.Summary,
        Home.FavoritesKey or Home.MostUsedKey => Home.FavoritesKey,
        _ => null,
    };

    /// Former shared plates imported as neighbours rather than one tall pile.
    public static string? SideBySide(HomeWidget w) => w.Collapsed ? null : w.Key switch
    {
        var k when PcPart.OnHome(k) is { } part => part.Shape switch
        {
            PcPartShape.Fader => FadersGroup,
            PcPartShape.Key => KeysGroup,
            _ => null,
        },
        _ => null,
    };

    /// The graph or the models set the lower edge if present. Otherwise the last block does.
    public static string Low(IReadOnlyList<string> keys) =>
        keys.Contains(TokenViews.Chart) ? TokenViews.Chart : keys.Contains(TokenViews.Models) ? TokenViews.Models : keys[^1];

    /// Whether two blocks are drawn as one where they meet.
    public static bool Together(string? one, string? other) =>
        one is not null && other is not null && !Home.Separate(one) && !Home.Separate(other)
        && Group(one) is { } group && group == Group(other);
}
