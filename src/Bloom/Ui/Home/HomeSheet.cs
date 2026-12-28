using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The two views of a home: the page to edit and keep, and just what this window shows of it.
/// Widths and heights are decided before any row or card is made.
internal sealed class HomeSheet
{
    private readonly Dictionary<string, Section> blocks;
    private readonly Dictionary<string, Rect> boxes = [];
    private readonly int lines;
    private readonly Dictionary<(string, double), HomeSpec> specs = [];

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
        double full = HomeGrid.Track(window.Width);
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
        int columns = Home.Picked() is > 0 and var picked ? picked : 2;
        var fit = new HomeFit(room, full, (key, wide) =>
        {
            if (specs.TryGetValue((key, wide), out var spec)) return spec;
            return specs[(key, wide)] = blocks.TryGetValue(key, out var section) ? HomeBlockView.SpecOf(section, wide)
                : HomeSpec.Between(2, HomeSpec.Most, 4);
        });
        if (first)
        {
            var cuts = HomeColumns.Sane(Home.Cuts(columns), columns);
            Page = HomeFromColumns.Page(kept, columns, cuts, Modules, fit, HomeJoin.SideBySide);
            if (convert && !Home.Trial && kept.Count > 0)
            {
                var settings = Settings.Current;
                HomeBook.Previous ??= PreviousHome.Of(HomeState.Now(), settings.Width, settings.Width);
                Keep(Page, migrating: true);
            }
        }
        else
        {
            var places = kept.ConvertAll(w =>
            {
                int x = Math.Clamp(w.X, 0, HomeGrid.Tracks - 1);
                int width = w.W > 0 ? Math.Clamp(w.W, 1, HomeGrid.Tracks - x) : HomeGrid.Tracks - x;
                int high = w.H > 0 ? Math.Min(w.H, HomeSpec.Most) : fit.Spec(w.Identity, width).Usual;
                return new HomePlace(w.Identity, x, width, high, w.Own);
            });
            Page = new HomePage(places, Math.Clamp(Home.Room, 1, 256), Math.Clamp(Home.Wide, 6, HomeGrid.Tracks));
        }
        if (HomeHistory.Free is { } free && !Home.Trial && free.Places.Count == blocks.Count + 1
            && blocks.Keys.All(k => free[k] is not null))
            Page = free;
        // Off-screen, lay out the local blocks among the places kept for the rest. At the real opening
        // an empty block must give back its place, even when exactly the same local blocks are all there is.
        Reserved = preparing && !first && kept.Count > blocks.Count && kept.TrueForAll(w => w.W > 0 && w.H > 0);
        if (previous is not null && previous.Reserved == Reserved && previous.Window == window && previous.Page.Same(Page)
            && blocks.Count == previous.blocks.Count && blocks.Keys.All(previous.blocks.ContainsKey)
            && previous.specs.All(pair => fit.At(pair.Key.Item1, pair.Key.Item2) == pair.Value))
        {
            Fit = fit with { Track = previous.Fit.Track };
            (Frame, Shown, Folded, Active) = (previous.Frame, previous.Shown, previous.Folded, previous.Active);
            (Origin, Height, lines, boxes) = (previous.Origin, previous.Height, previous.lines, previous.boxes);
            Join(all);
            return;
        }
        var tree = Reserved ? Page.Tree : HomeMoves.Without(Page.Tree, key => key != HomeSizing.Free && !blocks.ContainsKey(key));
        fit = fit.For(Page);
        Fit = fit;
        var settled = tree is null ? null : HomeWidths.Settle(tree, fit.Needs);
        Folded = tree is not null && settled is null;
        var shown = settled ?? (tree is null ? null : HomeWidths.Fold(tree, fit.Needs));
        Shown = new HomePage(shown is null ? [] : Page.In(fit, shown), room, Page.Wide);
        Active = Folded ? Page with { Places = HomeCut.Flat(tree!, Page.Places) } : Shown;
        Join(all);
        if (shown is not null) Frame = HomeFrame.Of(shown, Shown.Places, fit.Track);
        double ends = Math.Max(HomeGrid.Ends, (window.Height - HomeGrid.High(room)) / 2);
        Origin = new Vector(HomeGrid.Edge + (full - fit.Track) * HomeGrid.Tracks / 2, ends);
        Height = (Frame?.Box.Height ?? 0) + 2 * ends;
        foreach (var at in Shown.Places)
        {
            lines |= 1 << at.X | 1 << at.End;
            boxes[at.Key] = Rect.Offset(Frame!.BoxOf(at.Key), Origin);
        }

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
    internal void ReplaceContents(Section s) => blocks[s.HomeKey!] = s;

    public HomeFit With(string key, Section section) => Fit with
    {
        At = (id, wide) => id == key ? HomeBlockView.SpecOf(section, wide) : Fit.At(id, wide),
    };

    /// All faces get one line of names, even when a block on its own would have no heading.
    public HomeFit Stacked(string over, string under, Section? tile) => Fit with
    {
        At = (key, wide) => key != under ? Fit.At(key, wide) :
            HomeBlockView.Stack(HomeBlockView.SpecOf(blocks[under], wide, true), HomeBlockView.SpecOf(tile ?? blocks[over], wide, true)),
    };

    private readonly Dictionary<string, string[]> groups = [];

    public IReadOnlyList<string> Members(string key) => groups.TryGetValue(key, out var group) ? group : [key];
    public IEnumerable<string[]> Groups => groups.Values.Distinct();

    private void Join(IEnumerable<HomeWidget> all)
    {
        foreach (var group in all.Where(w => w.Group is not null && blocks.ContainsKey(w.Identity)).GroupBy(w => w.Group))
        {
            string[] keys = [.. group.Select(w => w.Identity)];
            if (!HomeGroups.Whole(Active, keys) || !HomeGroups.Whole(Shown, keys)) continue;
            foreach (string key in keys) groups[key] = keys;
        }
    }

    public HomeHead Head(string key) => HomeBlockView.HeadOf(blocks[key]);

    public HomeSurface Surface(string key) => blocks.GetValueOrDefault(key)?.Plate ?? HomeSurface.Card;

    /// A block with faint words in it has no plate under them (Palette.FaintOnGlass).
    public bool FaintOnGlass => blocks.Values.Any(s => s.Plate == HomeSurface.Clear &&
        Home.KindKey(s.HomeKey!) is not ("heading" or "picture" or Home.FavoritesKey or Home.MostUsedKey));

    public Rect Box(string key) => boxes.GetValueOrDefault(key, Rect.Empty);

    public HomeSpot Spot(Section s)
    {
        var p = Shown[s.HomeKey!]!.Value;
        int cuts = lines >> p.X & ((1 << p.W) - 2);
        return new HomeSpot(Box(p.Key).Width, p.H, HomeBlockView.HeadOf(s), cuts, Fit.Track);
    }

    /// A block made of several keeps its parts together. A hidden one stays in the page, in order.
    public void Keep(HomePage page, bool migrating = false, string? separate = null)
    {
        if (!migrating)
        {
            if (!Home.Trial) HomeHistory.Free = page[HomeSizing.Free] is not null ? page : null;
            page = HomeSizing.Filled(page, Fit.Editing(page));
        }
        var all = Home.Order();
        var byKey = all.ToDictionary(w => w.Identity);
        List<HomeWidget> order = [];
        int columns = Math.Clamp(page.Places.Select(p => p.X).Distinct().Count(), 1, Home.MaxColumns);
        int Edge(int at) => (int)Math.Round((double)at * columns / HomeGrid.Tracks);
        foreach (var p in page.Places)
        {
            if (!byKey.ContainsKey(p.Key)) continue;
            var parts = blocks.GetValueOrDefault(p.Key)?.HomeParts;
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
                if (migrating) continue; // retain even a split between tracks in the older format
                int column = Math.Min(Edge(p.X), columns - 1);
                w.Column = column;
                int span = Math.Max(1, Edge(p.End) - column);
                w.Span = span == 1 ? null : span;
                if (w.Collapsed || w.Key == Home.MostUsedKey || parts is not null && key != HomeJoin.Low(parts)) continue;
                var head = w.KnownHead ?? HomeHead.Small;
                int body = Math.Max(1, p.H - HomeSpot.Around(head));
                if (Home.IsList(w.Key)) w.Count = p.Own ? Math.Min(Home.CountMax, body) : null;
                else w.Height = p.Own ? HomeGrid.High(p.H) - (int)head * HomeGrid.Module : null;
            }
        }
        if (!migrating)
        {
            foreach (var group in Groups)
            {
                if (HomeGroups.Whole(page, group)) continue;
                foreach (var item in all)
                    if (group.Contains(item.Identity)) item.Group = null;
            }
            // A block which had nothing to show belongs next to its old neighbour when it comes back.
            int after = 0;
            foreach (var w in all)
                if (!byKey.ContainsKey(w.Identity)) after = order.IndexOf(w) + 1;
                else order.Insert(after++, w);
            all.Clear();
            all.AddRange(order);
        }
        Home.SetGrid(page, migrating ? null : columns);
    }
}
