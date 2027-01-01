using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using static Bloom.Core.HomePart;
using static Bloom.Core.HomePrecision;

namespace Bloom.Core;

/// The home at one step of an edit. A step makes another one, so the way back is just the plan before it. `room`: the height
/// of the window if the home fitted it when the edit began, else 0: only automatic heights look at it. `wide`: as for HomePage.
internal sealed class HomePlan(HomePart? root, double room, int wide, HomeFit fit)
{
    public HomePart? Root => root;
    public double Room => room;
    public int Wide => wide;
    public HomeFit Fit => fit;

    /// Where the blocks are drawn, worked out once.
    public IReadOnlyDictionary<string, HomeBox> Boxes => field ??= root is null ? [] : HomePlanLayout.Boxes(root, room, fit);

    public double High => Boxes.Count == 0 ? 0 : Boxes.Values.Max(b => b.Bottom);

    /// The blocks themselves in dip, without the gaps after them.
    public IReadOnlyDictionary<string, Rect> Faces => field ??= root is null ? new Dictionary<string, Rect>() : root.Blocks.ToDictionary(b => b.Key, b =>
        Boxes[b.Key] is var box && (box.Left + b.LeftStrip) * fit.Track is var left
            ? new Rect(left, box.Top, Math.Max(0, (box.Right - b.RightStrip) * fit.Track - HomeGrid.Gap - left), Math.Max(0, box.Height - HomeGrid.Gap)) : default);

    /// The block at a point in the measures of HomeBox.
    public string? At(Point p) => Boxes.Where(b => p.X >= b.Value.Left && p.X < b.Value.Right && p.Y >= b.Value.Top && p.Y < b.Value.Bottom).Select(b => b.Key).FirstOrDefault();

    public HomeKept Kept => field ??= new(root, room, wide);

    public HomePlan With(HomePart? parts) => With(parts, room);
    public HomePlan With(HomePart? parts, double high) => new(parts, high, wide, fit);

    /// The same for another window, or for blocks that show something else now.
    public HomePlan For(HomeFit other) =>
        new(root is null ? null : HomePlanLayout.Turned(HomePlanShape.Fit(root, HomeGrid.Tracks, other) ?? root, HomeGrid.Tracks, other), room, wide, other);

    /// The same with another name for the place of block `key`.
    public HomePlan Renamed(string key, string name) => new(root?.Map(b => b.Key == key ? b with { Key = name } : b), room, wide, fit);

    public HomeBox Bounds(IEnumerable<string> keys) => keys.Select(k => Boxes[k]).Aggregate((a, b) => a.Union(b));

    /// Whether its blocks are drawn just there.
    public bool Stands(IReadOnlyDictionary<string, HomeBox> there) => Boxes.Count == there.Count
        && Boxes.All(b => there.TryGetValue(b.Key, out var box) && box.Covers(b.Value) && b.Value.Covers(box));

    /// The plan of a page as it is drawn. `kept`: how the edit left it, which counts as long as it stands there.
    public static HomePlan Of(HomePage shown, HomeFit fit, HomeKept? kept = null)
    {
        var empty = new HomePlan(null, 0, shown.Wide, fit);
        if (shown.Places.Count == 0) return empty;
        double window = fit.Room * HomeGrid.Module;
        if (!Tiles(shown.Places)) return Loose();
        List<Block> blocks = [];
        Dictionary<string, HomeBox> boxes = [];
        foreach (var (place, cell) in shown.Places.Zip(HomeCell.Read(shown)))
        {
            blocks.Add(Block(place, cell.Box.Height) with { LeftStrip = cell.LeftStrip, RightStrip = cell.RightStrip });
            boxes.Add(place.Key, cell.Box);
        }
        // A plate whose members no longer make a rectangle is none.
        var plates = shown.Plates.Where(g => HomeGroups.Whole(shown, g.Value)).Select(g => (g.Key, g.Value)).ToArray();
        if (kept?.Root is { } root && kept.Wide == shown.Wide && kept.For(fit) is var left && left.Stands(boxes)
            && blocks.TrueForAll(b => root.Find(b.Key)!.Own == b.Own) && HomePlanCut.Same(HomePlanCut.Plates(root), plates)) return left;
        double room = boxes.Values.Max(b => b.Bottom) <= window + Epsilon ? window : 0;
        return HomePlanCut.Of(blocks, plates, boxes, room, empty) ?? HomePlanCut.Of(blocks, [], boxes, room, empty) ?? Loose();

        // The places of a damaged page leave a hole, lie over each other or have no line between them. Only its tracks and rows can be trusted.
        HomePlan Loose()
        {
            var rows = shown.Places.ToDictionary(p => p.Key, p => p with { Remainder = 0 });
            var loose = empty.With(HomePlanCut.Parts(HomeCut.Tree([.. rows.Values])!, key => Block(rows[key], rows[key].H * HomeGrid.Module)));
            return loose.High <= window + Epsilon ? loose.With(loose.Root, window) : loose;
        }

        // A height made by hand is only ever drawn higher. One that says more is damaged.
        Block Block(HomePlace place, double drawn) => new(place.Key, place.Own ? Math.Min(place.Given, drawn) : place.Given, place.Own)
        {
            Open = place.Open ?? (!place.Own && fit.Spec(place).Closed ? place.Given : null),
        };
    }

    /// The home, once it is let go, as another window shows it where that can be too narrow for its columns.
    public HomePlan Narrow(HomeFit window) => Page.Tree is not { } tree ? For(window)
        : Of(window.Folds(tree) ? Page.Narrow(window, tree) : Page.View(window, window.Of(tree)), window);

    /// The page to keep, once the plan is let go. An older version reads its whole tracks and rows by themselves.
    public HomePage Page => field ??= Closed(this.Settle());

    private static HomePage Closed(HomePlan plan)
    {
        List<HomePlace> places = [];
        Dictionary<string, string[]> plates = [];
        if (plan.Root is { } all) Add(all, 0, HomeGrid.Tracks);
        return new HomePage(places, plan.Fit.Room, plan.Wide) { Plates = plates, Planned = true }.AtEdges(plan.Fit);

        void Add(HomePart part, int x, int end)
        {
            if (part.Group is { } id) plates[id] = [.. part.Keys];
            if (part is Block block) places.Add(Place(block, x, end));
            else if (part is Pile pile)
            {
                foreach (var one in pile.Parts) Add(one, x, end);
            }
            else if (part is Row row)
            {
                // In a window that got too narrow for them the columns keep the tracks they had in the wider one.
                int[] least = [.. row.Parts.Select(p => HomePlanLayout.Whole(p, plan.Fit))];
                if (least.Sum() > end - x) least = [.. row.Parts.Select(Columns)];
                int left = least.Sum();
                for (int i = 0; i < least.Length; i++)
                {
                    left -= least[i];
                    int next = i == least.Length - 1 ? end : Math.Max(x + least[i], Math.Min(Whole(plan.Bounds(row.Parts[i].Keys).Right), end - left));
                    Add(row.Parts[i], x, next);
                    x = next;
                }
            }
        }

        static int Columns(HomePart part) => part is Row row ? row.Parts.Sum(Columns) : part is Pile pile ? pile.Parts.Max(Columns) : 1;

        HomePlace Place(Block block, int x, int end)
        {
            var box = plan.Boxes[block.Key];
            return new HomePlace(block.Key, x, end - x, 0, block.Own)
            {
                LeftShift = Clean(box.Left + block.LeftStrip - x),
                RightShift = Clean(box.Right - block.RightStrip - end),
            }.Drawn(box, block);
        }
    }
}
