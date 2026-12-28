using System;
using System.Linq;

namespace Bloom.Core;

/// What a home is laid out for: the modules there is room for, how wide a track is (HomeGrid.Track), and what each block can
/// be on a plate as wide as that many dip.
internal sealed record HomeFit(int Room, double Track, Func<string, double, HomeSpec> At)
{
    private const int UsualTracks = 4;

    /// How much more of a track is tried at a time, in dip (Editing).
    private const double Wider = 1 / 3.0;

    /// A free place (HomeSizing.Free) can be anything.
    private static readonly HomeSpec Anything = HomeSpec.Between(1, HomeSpec.Most, 1, 1);

    /// What block `key` can be on so many tracks.
    public HomeSpec Spec(string key, int tracks) => key == HomeSizing.Free ? Anything : At(key, HomeGrid.Wide(tracks, Track));

    /// The tracks block `key` takes at the least.
    public int Needs(string key) => HomeGrid.TracksFor(Spec(key, UsualTracks).Wide, Track);

    /// The tree as it fits the width: every block with the room it needs, or a row on more lines than kept.
    public HomeTree Of(HomeTree tree) => HomeWidths.Settle(tree, Needs) ?? HomeWidths.Fold(tree, Needs);

    /// Whether the window is too narrow for the tree as it is kept, so that rows of it stand on more lines.
    public bool Folds(HomeTree tree) => HomeWidths.Settle(tree, Needs) is null;

    /// The same for the blocks of `page`, whose tracks are narrower where it is narrower than the window (HomePage.Wide); with
    /// no room for them there it is as wide as the window.
    public HomeFit For(HomePage page)
    {
        if (page.Wide >= HomeGrid.Tracks) return this;
        var own = this with { Track = Track * page.Wide / HomeGrid.Tracks };
        double all = HomeGrid.Wide(HomeGrid.Tracks, own.Track);
        return page.Places.Any(p => own.Spec(p.Key, UsualTracks).Wide > all) || page.Tree is { } tree && own.Folds(tree) ? this : own;
    }

    /// What `page` is changed for: as here, or, where it is folded, the narrowest window it would stand in as it is kept. A
    /// change made while it is folded is one it can have when there is room again.
    public HomeFit Editing(HomePage page)
    {
        var fit = this;
        if (page.Tree is { } tree)
            while (fit.Folds(tree)) fit = fit with { Track = fit.Track + Wider };
        return fit;
    }

    /// The blocks of `page` where they are seen.
    public HomeFrame Frame(HomePage page)
    {
        var tree = Of(page.Tree!);
        return HomeFrame.Of(tree, page.In(this, tree), Track);
    }
}
