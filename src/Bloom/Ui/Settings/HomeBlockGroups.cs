using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ui;

/// 설정 › 런처 › 홈 블록's two lists: the blocks on the home and those that can be put in, both in the home's order, which
/// goes column by column. A block switched here keeps its place in them (Set); they are made anew once the home was
/// changed elsewhere (Stands).
internal sealed class HomeBlockGroups
{
    private string left = Home.Arrangement(); // the home as grouped, or as the last switch here left it

    private HomeBlockGroups(IReadOnlyList<string> shown, IReadOnlyList<string> rest) => (Shown, Rest) = (shown, rest);

    /// The keys of the blocks that were on the home, and of the others.
    public IReadOnlyList<string> Shown { get; }
    public IReadOnlyList<string> Rest { get; }

    public static HomeBlockGroups Now()
    {
        var all = Home.Order().ToLookup(OnHome, w => w.Identity);
        return new([.. all[true]], [.. all[false]]);
    }

    /// The home is still as it was when they were made, but for what was switched here.
    public bool Stands => left == Home.Arrangement();

    public void Set(string key, bool on)
    {
        Home.Switch(key, on);
        left = Home.Arrangement();
    }

    /// How many blocks are on the home now, and how many of the listed ones are not.
    public (int Shown, int Left) Counts()
    {
        int shown = Home.Order().Count(OnHome);
        return (shown, Shown.Count + Rest.Count - shown);
    }

    /// On, and not of a feature that is off, which takes its blocks off the home (Features.Shows).
    private static bool OnHome(HomeWidget w) => w.On && Features.Shows(w.Key);
}
