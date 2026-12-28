using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;

namespace Bloom.Ui;

/// The shapes in the menu. Each is the result of moving a real edge; an impossible size is never offered.
internal static class HomeSizes
{
    public static List<HomePage> Of(HomeSheet sheet, string key)
    {
        var start = sheet.Active;
        var fit = sheet.Fit.Editing(start);
        if (start[key] is not { } now) return [];
        var spec = fit.Spec(key, now.W);
        List<HomePage> sizes = [start];

        void Add(HomePage? sized)
        {
            if (sized is null) return;
            var page = sized.Rest(fit);
            if (page[key] is not { } p || sizes.Exists(q => q[key] is { } other && other.W == p.W && other.H == p.H)) return;
            sizes.Add(page);
        }

        int high = Enumerable.Range(1, HomeSpec.Most).LastOrDefault(spec.Has);
        foreach (int h in new[] { spec.Least, spec.Usual, high })
            if (h != now.H && h > 0)
                Add(HomeSizing.Foot(start, key, h, fit));

        if (!sheet.Folded)
        {
            foreach (int width in new[] { 4, 6, 8, HomeGrid.Tracks }.OrderBy(w => Math.Abs(now.W - w)))
            {
                if (sizes.Count == 5) break;
                if (width == now.W || width < fit.Needs(key)) continue;
                bool right = now.End < HomeGrid.Tracks || now.X == 0;
                Add(HomeSizing.Side(start, key, right, right ? width - now.W : now.W - width, fit));
            }
        }

        return [.. sizes.OrderBy(p => p[key]!.Value.W).ThenBy(p => p[key]!.Value.H)];
    }
}
