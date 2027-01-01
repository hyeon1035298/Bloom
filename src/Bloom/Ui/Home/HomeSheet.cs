using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The two views of a home: the page to edit and keep, and just what this window shows of it.
/// Widths and heights are decided before any row or card is made.
internal sealed partial class HomeSheet
{
    private readonly Dictionary<string, Section> blocks;
    private readonly Dictionary<string, Rect> boxes = [];
    private readonly int lines; // the tracks at which a block begins or ends
    private readonly double edge = HomePlate.FrameSide;
    private readonly Dictionary<(string, double), HomeSpec> specs = [], asked = []; // what the layout hangs on, and what was asked since
    private readonly HomeKept? edited; // the home of the edit, as far as the page cannot hold it
    private readonly HomePage? lent; // the page as it is while some of its blocks have nothing to show

    public Size Window { get; }
    public bool Live { get; }
    internal bool Reserved { get; }
    public HomePage Page { get; }
    public HomePage Shown { get; }
    public HomePage Active { get; }
    public HomeFit Fit { get; }
    public HomeFrame? Frame { get; }
    public Vector Origin { get; }
    public double Height { get; }
    public bool Folded { get; }

    public HomeSheet(List<Section> sections, Size window, bool convert = false, HomeSheet? previous = null, bool preparing = false)
    {
        Window = window;
        Live = convert;
        blocks = sections.ToDictionary(s => s.HomeKey!);
        int room = HomeGrid.Room(window.Height);
        double full = HomeGrid.Track(window.Width, edge);
        var all = Home.Order();
        var parts = sections.Where(s => s.HomeParts is not null).SelectMany(s => s.HomeParts!.Skip(1)).ToHashSet();
        var kept = all.FindAll(w => (w.On || blocks.ContainsKey(w.Identity)) && !parts.Contains(w.Identity));
        kept = HomeLayers.Showing(kept, blocks.ContainsKey);
        // A preview can supply blocks not in the saved home. Include them for this layout alone.
        if (!convert)
            foreach (var section in sections)
                if (!kept.Exists(w => w.Identity == section.HomeKey))
                    kept.Add(new HomeWidget { Key = section.HomeKey!, Column = section.HomeColumn, Span = section.HomeSpan });
        bool first = Home.Room <= 0 || !kept.Exists(w => w.W > 0);
        // The preparation pass reserves all kept places. The live page counts only the blocks with content.
        Reserved = preparing && !first && kept.Count > blocks.Count && kept.TrueForAll(w => w.W > 0 && w.H > 0);
        int columns = Home.Picked() is > 0 and var picked ? picked : 2;
        bool measuring = true;
        var fit = new HomeFit(room, full, (key, wide) =>
        {
            if (specs.TryGetValue((key, wide), out var spec) || asked.TryGetValue((key, wide), out spec)) return spec;
            spec = blocks.TryGetValue(key, out var section) ? HomeBlockView.SpecOf(section, wide)
                : HomeSpec.Between(2, HomeSpec.Most, 4);
            return (measuring ? specs : asked)[(key, wide)] = spec;
        });
        if (first)
        {
            var cuts = HomeColumns.Sane(Home.Cuts(columns), columns);
            Page = HomeFromColumns.Page(kept, columns, cuts, Modules, fit, HomeJoin.SideBySide);
            if (convert && !Home.Trial && kept.Count > 0)
            {
                var settings = Settings.Current;
                HomeBook.Previous ??= PreviousHome.Of(HomeState.Now(), settings.Width, settings.Width);
                KeepPage(Page, migrating: true);
            }
        }
        else
        {
            HashSet<string> marks = [];
            var places = kept.ConvertAll(w =>
            {
                var place = Saved(w, fit, out bool marked);
                if (marked) marks.Add(w.Identity);
                return place;
            });
            Page = new HomePage(places, Math.Clamp(Home.Room, 1, 256), Math.Clamp(Home.Wide, 6, HomeGrid.Tracks))
            {
                // One that never had a place, as it was switched on outside the edit, says nothing about the others.
                Planned = kept.Zip(places).All(k => k.First.W <= 0 || !blocks.ContainsKey(k.First.Identity) && !Reserved || HomePrecision.Planned(k.First, k.Second)),
            };
            var meanwhile = kept.ConvertAll(HomePrecision.Lent);
            if (!Reserved && blocks.Count < kept.Count && !meanwhile.Where((p, i) => p is null == blocks.ContainsKey(kept[i].Identity)).Any())
            {
                HomePlace[] rows = [.. meanwhile.OfType<(HomePlace Place, int Order)>().OrderBy(p => p.Order).Select(p => p.Place)];
                if (HomePrecision.Tiles(rows)) lent = (Page with { Places = rows }).Marked();
            }
            if (marks.Count > 0 && marks.SetEquals(Reserved ? kept.Select(w => w.Identity) : blocks.Keys))
            {
                // Count saved places just as we count live ones: a stack has one place whichever face shows.
                var saved = all.FindAll(HomePrecision.Marked);
                if (marks.SetEquals(HomeLayers.Showing(saved, blocks.ContainsKey).Select(w => w.Identity))) Page = Page.Marked();
            }
        }
        foreach (var p in Page.Places)
            if (!blocks.ContainsKey(p.Key) && Page.Places.FirstOrDefault(q => blocks.ContainsKey(q.Key) && OnePlace(p.Key, q.Key)).Key is { } with) sharing[p.Key] = with;
        Page = Page with
        {
            Plates = kept.Where(w => w.Group is not null).GroupBy(w => w.Group!)
                .Where(g => g.Count() > 1).ToDictionary(g => g.Key, g =>
                {
                    string[] keys = [.. g.Select(w => w.Identity)];
                    // A hidden member can still have the width from before a pull, or no place in this edit.
                    return HomeGroups.Whole(Page, keys) ? keys : keys.Where(blocks.ContainsKey).ToArray();
                }),
        };
        edited = Home.Trial || Reserved ? null : HomeHistory.Plan;
        if (previous is not null && previous.edited == edited && previous.edge == edge && previous.Reserved == Reserved && (lent is null ? previous.lent is null : previous.lent?.Same(lent) == true)
            && previous.Window == window && previous.Page.SameLayout(Page)
            && blocks.Count == previous.blocks.Count && blocks.Keys.All(previous.blocks.ContainsKey)
            && previous.specs.All(pair => fit.At(pair.Key.Item1, pair.Key.Item2) == pair.Value))
        {
            Fit = fit with { Track = previous.Fit.Track };
            (Frame, Shown, Folded, Active) = (previous.Frame, previous.Shown, previous.Folded, previous.Active);
            (Origin, Height, lines, boxes) = (previous.Origin, previous.Height, previous.lines, previous.boxes);
            measuring = false;
            Join();
            return;
        }
        var visible = lent is null ? Page : lent with { Plates = Page.Plates };
        if (!Reserved && Page.Plates.Values.Any(group => !group.All(blocks.ContainsKey)))
        {
            var plates = Page.Plates.ToDictionary(g => g.Key, g => g.Value.Where(blocks.ContainsKey).ToArray());
            visible = visible with { Plates = plates.Where(g => g.Value.Length > 1).ToDictionary() };
        }
        fit = fit.For(Page);
        Fit = fit;
        var tree = Reserved ? Page.Tree : VisibleTree(visible, blocks.ContainsKey);
        var settled = tree is null ? null : HomeWidths.Settle(tree, fit.Needs);
        Folded = tree is not null && settled is null;
        var shown = settled ?? (tree is null ? null : HomeWidths.Fold(tree, fit.Needs));
        Shown = Folded ? visible.Narrow(fit, tree!) : visible.View(fit, shown);
        Active = Folded ? visible with { Places = HomeCut.Flat(tree!, visible.Places) } : Shown;
        if (Folded)
        {
            // A hidden card can leave one column shorter. Edit the level page the wider window would show.
            var editing = fit.Editing(Active);
            if (!HomePrecision.Fits(Active.Places, editing) || !Active.CanKeepExact(Active.Places, editing)) Active = Active.View(editing, tree);
        }
        if (Active.Plates.Count > 0)
        {
            // A formerly empty member can reappear beyond the group. It must not veto unrelated edits.
            var whole = Active.Plates.Where(g => HomeGroups.Whole(Active, g.Value)).ToDictionary();
            Active = Active with { Plates = whole };
            Shown = Shown with { Plates = Folded ? whole.Where(g => HomeGroups.Whole(Shown, g.Value)).ToDictionary() : whole };
        }
        Join();
        if (shown is not null) Frame = HomeFrame.Of(shown, Shown.Places, fit.Track);
        double ends = HomeGrid.Inset(window.Height);
        Origin = new Vector(edge + (full - fit.Track) * HomeGrid.Tracks / 2, ends);
        Height = (Frame?.Box.Height ?? 0) + 2 * ends;
        lines = Lines(Shown);
        foreach (var at in Shown.Places) boxes[at.Key] = Rect.Offset(Frame!.BoxOf(at.Key), Origin);

        measuring = false;

        int? Modules(HomeWidget w)
        {
            Section? block = blocks.GetValueOrDefault(w.Identity);
            if (w.Collapsed) return null;
            if (block?.HomeParts is { } joined)
                w = all.Find(part => part.Identity == HomeJoin.Low(joined)) ?? w;
            if (w.Height is { } height)
                return (int)Math.Round(Math.Min(HomeSpec.Most, (height + HomeGrid.Module) / HomeGrid.Module));
            // Even an empty list has a saved row count. An icon strip counts apps instead of rows.
            if (w.Count is { } count && Home.IsList(w.Key) && w.Key != Home.MostUsedKey && block?.Strip != true)
                return Math.Clamp(count, 1, Home.CountMax) + HomeSpot.Around(block is null ? w.KnownHead ?? HomeHead.Small : HomeBlockView.HeadOf(block));
            return null;
        }
    }

    // The page stays laid out while a live block is exchanged. Let go of its old items and pictures with it.
    internal void ReplaceContents(Section s)
    {
        blocks[s.HomeKey!] = s;
        asked.Clear();
    }

    /// What stands at the place of block `key`: the parts drawn as one, or the faces of a stack.
    public IReadOnlyList<string> Faces(string key) => blocks[key].HomeParts ?? blocks[key].LayerKeys ?? [key];

    private readonly Dictionary<string, string[]> groups = [];

    public IReadOnlyList<string> Members(string key) => groups.TryGetValue(key, out var group) ? group : [key];
    public IEnumerable<string[]> Groups => groups.Values.Distinct();

    private void Join()
    {
        foreach (var keys in Shown.Plates.Values)
            foreach (string key in keys) groups[key] = keys;
    }

    public HomeHead Head(string key) => HomeBlockView.HeadOf(blocks[key]);

    public HomeSurface Surface(string key) => blocks.GetValueOrDefault(key)?.Plate ?? HomeSurface.Card;

    /// A normal block shares the liquid window's glass. A chosen tint still has its own card.
    public static bool Bare(HomeSurface face) => face == HomeSurface.Clear || (face == HomeSurface.Card && UiStyle.Lit);

    /// A block with faint words in it has no plate under them (Palette.FaintOnGlass).
    public bool FaintOnGlass => blocks.Values.Any(s => Bare(s.Plate) &&
        Home.KindKey(s.HomeKey!) is not ("heading" or "picture" or Home.FavoritesKey or Home.MostUsedKey));

    public Rect Box(string key) => boxes.GetValueOrDefault(key, Rect.Empty);

    public HomeSpot Spot(Section s) => Spot(s, Shown[s.HomeKey!]!.Value, lines, Box(s.HomeKey!).Width);

    /// What block `key` shows, and the spot it has as `name` in the home `to`, which is in the hand: the one it gets by that being let go.
    public (Section Section, HomeSpot Spot) Contents(string key, string name, HomePlan? to)
    {
        var s = blocks[key];
        return (s, to is null ? Spot(s) : Spot(s, to.Page[name]!.Value, Lines(to.Page), to.Faces[name].Width));
    }

    private HomeSpot Spot(Section s, HomePlace p, int lines, double wide) =>
        new(wide, HomePrecision.Modules(p), HomeBlockView.HeadOf(s), lines >> p.X & ((1 << p.W) - 2), Fit.Track);

    private static int Lines(HomePage page) => page.Places.Aggregate(0, (all, p) => all | 1 << p.X | 1 << p.End);

    /// A page laid out anew for all of the home, or one read in an older format. An edit keeps its plan.
    public void KeepPage(HomePage page, bool migrating = false) => Write(page, migrating);

    /// A block made of several keeps its parts together. A hidden one stays in the page, in order.
    private void Write(HomePage page, bool migrating = false, string? separate = null)
    {
        var all = Home.Order();
        var byKey = all.ToDictionary(w => w.Identity);
        List<HomeWidget> order = [];
        int columns = Math.Clamp(page.Places.Select(p => p.X).Distinct().Count(), 1, Home.MaxColumns);
        int Edge(int at) => (int)Math.Round((double)at * columns / HomeGrid.Tracks);
        foreach (var p in page.Places)
        {
            if (!byKey.ContainsKey(p.Key)) continue;
            var parts = blocks.GetValueOrDefault(p.Key)?.HomeParts ?? With(p.Key);
            if (separate is not null)
            {
                parts = p.Key == separate ? null : blocks.Values.FirstOrDefault(b => b.HomeParts?.Contains(p.Key) == true)?.HomeParts?
                    .Where(k => k != separate).ToList();
                if (parts is { Count: 1 }) parts = null;
            }
            if (byKey[p.Key].In is { } id) parts = [.. all.Where(w => w.On && w.In == id).Select(w => w.Identity)];
            foreach (string key in parts ?? [p.Key])
            {
                if (!byKey.Remove(key, out var w)) continue;
                order.Add(w);
                (w.X, w.W, w.H, w.Own) = (p.X, p.W, p.H, p.Own);
                // Any stack face can stand for its place. A joined block stands only by its first part.
                HomePrecision.Write(w, p, page.Exact && (key == p.Key || w.In is not null), page.Planned);
                if (migrating) continue; // retain even a split between tracks in the older format
                int column = Math.Min(Edge(p.X), columns - 1);
                w.Column = column;
                int span = Math.Max(1, Edge(p.End) - column);
                w.Span = span == 1 ? null : span;
                if (w.Collapsed || w.Key == Home.MostUsedKey || parts is not null && key != HomeJoin.Low(parts)) continue;
                var head = w.KnownHead ?? HomeHead.Small;
                int body = Math.Max(1, HomePrecision.Modules(p) - HomeSpot.Around(head));
                if (Home.IsList(w.Key)) w.Count = p.Own ? Math.Min(Home.CountMax, body) : null;
                else w.Height = p.Own ? p.Height - (int)head * HomeGrid.Module : null;
            }
        }
        foreach (var w in all) HomePrecision.Lend(w, null);
        // A hidden block may carry an older page's mark. Keep genuine fractional edges on it.
        foreach (var w in byKey.Values) HomePrecision.Unmark(w);
        if (!migrating)
        {
            // A block which had nothing to show belongs next to its old neighbour when it comes back.
            PutBack(order, all, w => byKey.ContainsKey(w.Identity));
            var complete = WithHidden(page, HomeLayers.Showing(order.FindAll(w => w.On), k => page[k] is not null).Select(w => w.Identity));
            Label(page, complete, order, separate);
            if (!page.Exact && !page.Places.Any(p => p.Fine) && page.CanKeepExact(page.Places, Fit)
                && Reopened(page, complete) is { } shown
                && shown.Places.Any(p => page[p.Key] != p))
                foreach (var p in page.Places)
                {
                    if (order.Find(w => w.Identity == p.Key) is not { } item) continue;
                    if (item.In is not { } stack) HomePrecision.Write(item, p, exact: true, page.Planned);
                    else
                        foreach (var layer in order.Where(w => w.On && w.In == stack))
                            HomePrecision.Write(layer, p, exact: true, page.Planned);
                }
            all.Clear();
            all.AddRange(order);
        }
        if (!migrating && !Home.Trial) HomeHistory.Plan = null;
        Home.SetGrid(page, migrating ? null : columns);
    }

    private static void PutBack<T>(List<T> order, IEnumerable<T> all, Func<T, bool> hidden)
    {
        int after = 0;
        foreach (var item in all)
            if (!hidden(item)) after = order.IndexOf(item) + 1;
            else order.Insert(after++, item);
    }

    // A hidden card between two siblings can split their row before it is removed from the tree.
    // Keep the saved cut across window heights; View decides whether to keep the heights as well.
    private static HomeTree? VisibleTree(HomePage page, Func<string, bool> present)
    {
        var live = page.Places.Where(p => present(p.Key)).ToList();
        if (live.Count == page.Places.Count) return page.Tree;
        if (live.Count > 0 && HomePrecision.Tiles(live)) return (page with { Places = live }).Tree;
        return HomeMoves.Without(page.Tree, key => !present(key));
    }

    // Page includes enabled cards. A drawn card absent from the new layout is leaving, not hidden.
    private bool Hidden(string key) => !blocks.ContainsKey(key) && Page[key] is not null;

    // A block with nothing to show which had no place of its own on the page: a face without its stack, or one just put in.
    private HomePlace? Left(string key) => !blocks.Keys.Any(k => Faces(k).Contains(key)) && Home.Of(key) is { W: > 0, H: > 0 } w ? Saved(w, Fit, out _) : null;

    private static HomePlace Saved(HomeWidget w, HomeFit fit, out bool marked)
    {
        int x = Math.Clamp(w.X, 0, HomeGrid.Tracks - 1);
        int width = w.W > 0 ? Math.Clamp(w.W, 1, HomeGrid.Tracks - x) : HomeGrid.Tracks - x;
        int high = w.H > 0 ? HomePrecision.Rows(w) : fit.Spec(w.Identity, width).Usual;
        return HomePrecision.Read(w, new HomePlace(w.Identity, x, width, high, w.Own), out marked);
    }

    private HomePage WithHidden(HomePage page, IEnumerable<string> order)
    {
        var saved = new List<HomePlace>();
        foreach (var key in order)
            if (!sharing.ContainsKey(key) && (page[key] ?? (Hidden(key) ? Page[key] : Left(key))) is { } p) saved.Add(p);
        return saved.Count > page.Places.Count ? page with { Places = saved } : page;
    }

    /// The only writer of a plate's name. A place on the page has the name its plate has there, on every face of a stack and on
    /// the first part of a joined block. What is hidden keeps its own while the plate around it is still whole.
    private void Label(HomePage page, HomePage complete, List<HomeWidget> order, string? separate)
    {
        var known = Active.Plates.Values.SelectMany(g => g).ToHashSet();
        var was = order.Where(w => w.Group is not null).ToDictionary(w => w.Identity, w => w.Group!);
        var faces = order.Where(w => w.Group is not null).GroupBy(w => w.Group!).ToDictionary(g => g.Key, g => g.First().Plate);
        var names = new Dictionary<string, string?>();
        foreach (var p in page.Places)
        {
            string? id = page.Plates.FirstOrDefault(g => g.Value.Contains(p.Key)).Key;
            // The window could not show this plate, so the page says nothing about it.
            if (id is null && p.Key != separate && Before(p.Key) is { } old && !known.Contains(old)) id = was.GetValueOrDefault(old);
            names[p.Key] = id;
        }
        foreach (var key in complete.Places.Select(p => p.Key))
            if (page[key] is null) names[key] = was.GetValueOrDefault(key);

        foreach (string id in names.Values.OfType<string>().Distinct().ToArray())
        {
            var keys = names.Where(n => n.Value == id).Select(n => n.Key).ToArray();
            if (HomeGroups.Whole(complete, keys)) continue;
            // A returning member must not follow a plate which moved while it was empty.
            bool whole = HomeGroups.Whole(page, [.. keys.Where(k => page[k] is not null)]);
            foreach (string key in keys)
                if (!whole || page[key] is null) names[key] = null;
        }

        var stacks = order.Where(w => w is { On: true, In: not null } && names.ContainsKey(w.Identity)).ToLookup(w => w.In!, w => names[w.Identity]);
        foreach (var w in order)
        {
            if (!names.TryGetValue(w.Identity, out var id))
            {
                // What was off the home before this edit is no part of it.
                if (!w.On && Before(w.Identity) is null) continue;
                if (w is { On: true, In: { } stack }) id = stacks[stack].FirstOrDefault();
            }
            if (id is not null && w.Group != id && faces.TryGetValue(id, out var face)) (w.Apart, w.Plate) = (true, face);
            w.Group = id;
        }

        // The block that had this place, by its own name or by that of a part or face that has left it.
        string? Before(string key) => blocks.ContainsKey(key) ? key
            : blocks.Keys.FirstOrDefault(k => Faces(k).Contains(key)) is { } head
                && (page[head] is null || head == separate) ? head : null;
    }

    // A hidden card also counts towards the old height when the window is filled.
    private HomePage? Reopened(HomePage page, HomePage complete)
    {
        if (page.Places.Count == 0 || ReferenceEquals(page, complete)) return null;
        var fit = (Fit with { Track = HomeGrid.Track(Window.Width, edge) }).For(complete);
        if (Folded) fit = fit.Editing(page);
        var tree = VisibleTree(complete, key => page[key] is not null);
        return tree is null ? null : complete.View(fit, fit.Of(tree));
    }
}
