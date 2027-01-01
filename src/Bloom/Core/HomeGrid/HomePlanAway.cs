using System.Collections.Generic;
using System.Linq;
using static Bloom.Core.HomePart;

namespace Bloom.Core;

/// Blocks that have nothing to show while the home is edited. They are not in its plan, and the page keeps a place for them.
internal static class HomePlanAway
{
    /// The plan with the blocks `away` in it again, each beside the neighbour it had. `old`: the home as it was with them.
    public static HomePlan Back(HomePlan plan, HomePlan old, IReadOnlyCollection<string> away)
    {
        if (old.Root is not { } root) return plan;
        foreach (string key in root.Keys.Where(away.Contains)) plan = Back(plan, old, root.PathTo([key])!);
        foreach (var (id, keys) in HomePlanCut.Plates(root))
        {
            string[] seen = [.. keys.Where(k => !away.Contains(k))];
            if (seen.Length == keys.Length) continue;
            // Only on a plate that still has all the others. What of it could be seen is as the edit left it.
            var now = HomePlanCut.Plates(plan.Root!).Where(p => p.Keys.Any(seen.Contains)).ToList();
            if (seen.Length > 1 ? now is [var same] && same.Id == id && same.Keys.Length == seen.Length : now.Count == 0)
                plan = HomePlanGroups.Group(plan, [.. keys.Where(plan.Boxes.ContainsKey)], id) ?? plan;
        }
        return plan;
    }

    private static HomePlan Back(HomePlan plan, HomePlan old, List<HomePart> path)
    {
        var block = (Block)path[^1] with { LeftStrip = 0, RightStrip = 0 };
        if (plan.Root is not { } root) return plan.With(block);
        var box = old.Boxes[block.Key];
        string[] row = path.ElementAtOrDefault(path.Count - 2) is Row beside ? [.. beside.Keys.Where(plan.Boxes.ContainsKey)] : [];
        var held = new HomeHeld([block.Key], block, plan, plan, new HomeSize(box.Width, box.Height), [], row);
        return (Places().Select(held.Land).FirstOrDefault(home => home is not null) ?? plan.With(new Pile([root, block]))).Settle();

        // Under or after the nearest part before it, else over or before the nearest after it, then the same for the part it was in.
        IEnumerable<HomeLanding> Places()
        {
            for (int i = path.Count - 1; i > 0; i--)
            {
                var over = (Line)path[i - 1];
                int at = over.Parts.IndexOf(path[i]);
                for (int n = at - 1; n >= 0; n--)
                    if (Left(over.Parts[n]) is { Length: > 0 } keys) yield return new(over is Pile ? HomeSide.Below : HomeSide.Right, keys);
                for (int n = at + 1; n < over.Parts.Length; n++)
                    if (Left(over.Parts[n]) is { Length: > 0 } keys) yield return new(over is Pile ? HomeSide.Above : HomeSide.Left, keys);
            }
            yield return new(HomeSide.Below, [.. root.Keys]);
        }

        string[] Left(HomePart part) => [.. part.Keys.Where(plan.Boxes.ContainsKey)];
    }
}
