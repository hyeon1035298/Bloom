using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// The blocks that are drawn as one where they stand one after another (HomeJoin).
internal sealed partial class Engine
{
    /// Each run of them in a column that are as wide, a folded one left out, put together by `join` in the place of its first.
    private static void JoinBlocks(List<Section> sections, Func<List<Section>, Section> join)
    {
        int kept = Home.Kept();
        int Columns(Section s) => Home.KeptBits(s.HomeColumn, s.HomeSpan, kept);
        for (int i = 0; i < sections.Count; i++)
        {
            var first = sections[i];
            if (first.Collapsed || HomeJoin.Group(first.HomeKey) is null) continue;
            int over = Columns(first);
            var run = sections.Skip(i).Where(s => (Columns(s) & over) != 0)
                .TakeWhile(s => !s.Collapsed && HomeJoin.Together(first.HomeKey, s.HomeKey) && s.HomeSpan == first.HomeSpan && Columns(s) == over).ToList();
            if (run.Count < 2) continue;
            var joined = join(run);
            Stand(joined, run);
            sections[i] = joined;
            sections.RemoveAll(run.Contains);
        }
    }

    /// `joined` in the place of the first of the blocks it is drawn for and as wide as they are. It has no height of its
    /// own set: each part has the one set for it, and it is as high as they are together.
    private static void Stand(Section joined, List<Section> parts)
    {
        var first = parts[0];
        (joined.HomeKey, joined.HomeColumn, joined.HomeSpan, joined.HomeApart) = (first.HomeKey, first.HomeColumn, first.HomeSpan, first.HomeApart);
        joined.HomeParts = [.. parts.Select(p => p.HomeKey!)];
    }
}
