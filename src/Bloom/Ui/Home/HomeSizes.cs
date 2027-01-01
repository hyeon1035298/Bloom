using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ui;

/// The sizes offered for a block in its menu, each with the home as it is then. They come about at the edges a hand pulls: the
/// lower one and the right one, or the left one where the block ends the home.
internal static class HomeSizes
{
    private const int Offered = 5;

    public sealed record Size(int Wide, int High, HomePlan Home);

    /// A size in whole tracks and rows.
    public static (int Wide, int High) Whole(HomeBox box) =>
        (Math.Max(1, (int)Math.Round(box.Width)), Math.Max(1, (int)Math.Round(box.Height / HomeGrid.Module)));

    public static List<Size> Of(HomeSheet sheet, string key)
    {
        if (sheet.Seen is var home && home.Root?.Find(key) is not { } block) return [];
        var now = home.Boxes[key];
        List<Size> sizes = [];
        Add(home);

        var designed = new[] { HomePlanLayout.Least(block, now.Width, home.Fit), HomePlanLayout.Tall(block, now.Width, home.Fit), HomePlanLayout.Full(block, now.Width, home.Fit) };
        foreach (double high in designed)
            if (high != now.Height) Add(HomePlanLines.Foot(home, key, high - now.Height));

        var grips = new HomeGrips(home, sides: !sheet.Folded);
        if ((grips.Side([key], right: true) ?? grips.Side([key], right: false)) is { } side)
            foreach (int wide in new[] { 4, 6, 8, HomeGrid.Tracks }.OrderBy(w => Math.Abs(now.Width - w)))
            {
                if (sizes.Count == Offered) break;
                if (wide < home.Fit.Needs(key)) continue;
                double by = wide - now.Width;
                Add(HomePlanLines.Pull(side.Start, side.Upright, side.Leading ? -by : by));
            }

        return [.. sizes.OrderBy(s => s.Wide).ThenBy(s => s.High)];

        void Add(HomePlan to)
        {
            var (wide, high) = Whole(to.Boxes[key]);
            if (!sizes.Exists(s => s.Wide == wide && s.High == high)) sizes.Add(new Size(wide, high, to));
        }
    }
}
