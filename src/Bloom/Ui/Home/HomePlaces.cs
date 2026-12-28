using System.Windows;
using Bloom.Core;

namespace Bloom.Ui;

/// A place in the home for a block in the hand or pressed in the drawer. All changes are to a copy of
/// the page as it was when the block was lifted; the home itself changes only on release.
internal static class HomePlaces
{
    public static HomePage Add(HomePage page, string key, HomeFit window)
    {
        if (page[key] is not null) return page;
        var fit = window.Editing(page);
        return HomeAdding.InFree(page, key, fit) ?? HomeAdding.Anywhere(HomeSizing.Filled(page, fit), key, fit);
    }

    public static HomePage? Drop(HomePage start, HomePage now, string key, Point p, HomeFit window, bool swap)
    {
        if (now.Tree is null) return Add(start, key, window);
        if (now[HomeSizing.Free] is not null || swap && start[key] is not null)
        {
            var frame = window.Frame(now);
            var fit = window.Editing(start);
            if (start.Tree is { } tree && start[HomeSizing.Free] is not null && frame.BoxOf(HomeSizing.Free).Contains(p))
            {
                if (start[key] is null) return HomeAdding.InFree(start, key, fit);
                var rest = HomeMoves.Without(tree, key);
                if (rest?.PathTo(HomeSizing.Free) is not { } path) return null;
                var placed = HomeWidths.Settle(rest.With(path, new HomeTree.Block(key)), fit.Needs);
                return placed is null ? null : start.After(placed, fit);
            }
            if (swap && start[key] is not null && start.Tree is { } before)
            {
                foreach (var place in start.Places)
                {
                    if (place.Key is HomeSizing.Free || place.Key == key || !frame.BoxOf(place.Key).Contains(p)) continue;
                    var moved = HomeWidths.Settle(HomeMoves.Swap(before, key, place.Key), fit.Needs);
                    return moved is null ? null : start.After(moved, fit);
                }
            }
        }
        return HomeCarry.To(start, now, key, p, window);
    }
}
