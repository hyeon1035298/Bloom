using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;

namespace Bloom.Core;

/// Fractions of tracks and rows are optional refinements of a complete, independently readable grid.
/// An older writer can move a block and round-trip unknown properties. Never put its old edges back.
internal static class HomePrecision
{
    private const string Field = "homeEdges", LentField = "homeLent", GivenField = "homeOwn", LentGivenField = "homeLentOwn";

    /// Past this many rows a height cannot be real, and sharing it out would take long.
    private const int MostRows = HomeSpec.Most * HomeGrid.Tracks;
    internal const double Epsilon = 1e-6;

    public static int Whole(double n) => (int)Math.Floor(n + .5 + Epsilon);
    public static double Clean(double n) => Math.Abs(n) < Epsilon ? 0 : n;

    public static int Modules(HomePlace p) => Modules(p.Height);

    public static int Modules(double height) => Math.Max(1, (int)Math.Floor((height + HomeGrid.Gap + Epsilon) / HomeGrid.Module));

    private static bool Edges(HomeWidget widget, Span<double> n, string field = Field)
    {
        if (widget.Extra is null || !widget.Extra.TryGetValue(field, out var data)
            || data.ValueKind != JsonValueKind.Array || data.GetArrayLength() != n.Length) return false;
        for (int i = 0; i < n.Length; i++)
            if (data[i].ValueKind != JsonValueKind.Number || !data[i].TryGetDouble(out n[i]) || !double.IsFinite(n[i])) return false;
        return true;
    }

    public static bool Marked(HomeWidget widget)
    {
        Span<double> n = stackalloc double[6];
        return Edges(widget, n) && n[3] == 0 && n[4] == 0 && n[5] == 0;
    }

    public static void Unmark(HomeWidget widget)
    {
        if (Marked(widget)) Set(widget, Field, null);
    }

    public static HomePlace Read(HomeWidget widget, HomePlace p, out bool exact)
    {
        return Given(widget, Edged(widget, p, out exact), GivenField);
    }

    /// The place `p` with the height the block was given and the one it has open, as far as they were for this place and a hand can
    /// give them.
    private static HomePlace Given(HomeWidget widget, HomePlace p, string field)
    {
        Span<double> n = stackalloc double[4];
        if (!Edges(widget, n, field) || n[0] != p.H || n[1] != p.Remainder) return p;
        if (Can(n[2])) p = p with { Given = n[2] };
        return Can(n[3]) ? p with { Open = n[3] } : p;

        static bool Can(double high) => high is > 0 and <= HomeSpec.Most * HomeGrid.Module + Epsilon;
    }

    private static double[]? Given(HomePlace p, bool planned) => planned || p.Lent || p.H > HomeSpec.Most || p.Open is not null ? [p.H, p.Remainder, p.Given, p.Open ?? 0] : null;

    /// Whether `widget` has its place `p` from a page with the heights its blocks were given.
    public static bool Planned(HomeWidget widget, HomePlace p)
    {
        Span<double> n = stackalloc double[4];
        return Edges(widget, n, GivenField) && n[0] == p.H && n[1] == p.Remainder;
    }

    /// The rows of a saved block. More than a hand can make are true only with what the block was given itself: it ends a column
    /// beside a higher one.
    public static int Rows(HomeWidget widget)
    {
        Span<double> n = stackalloc double[4];
        return widget.H <= HomeSpec.Most || widget.H <= MostRows && Edges(widget, n, GivenField) && n[0] == widget.H ? widget.H : HomeSpec.Most;
    }

    private static HomePlace Edged(HomeWidget widget, HomePlace p, out bool exact)
    {
        exact = false;
        Span<double> n = stackalloc double[6];
        if (!Edges(widget, n)) return p;
        if (n[0] != p.X || n[1] != p.W || n[2] != p.H || Math.Abs(n[5]) >= HomeGrid.Module
            || p.X + n[3] < 0 || p.End + n[4] > HomeGrid.Tracks || p.W + n[4] <= n[3]) return p;
        exact = n[3] == 0 && n[4] == 0 && n[5] == 0;
        return p with { LeftShift = n[3], RightShift = n[4], Remainder = n[5] };
    }

    public static HomePlace Read(HomeWidget widget, HomePlace p) => Read(widget, p, out _);

    public static void Write(HomeWidget widget, HomePlace p, bool exact = false, bool planned = false)
    {
        Set(widget, Field, exact || p.Fine ? new double[] { p.X, p.W, p.H, p.LeftShift, p.RightShift, p.Remainder } : null);
        Set(widget, GivenField, Given(p, planned));
    }

    private static void Set(HomeWidget widget, string field, double[]? value)
    {
        if (value is null && widget.Extra?.ContainsKey(field) != true) return;
        // HomeWidget.Copy is shallow, so the history and the drawer may still share this dictionary.
        Dictionary<string, JsonElement> extra = widget.Extra is null ? [] : new(widget.Extra);
        if (value is not null) extra[field] = JsonSerializer.SerializeToElement(value);
        else extra.Remove(field);
        widget.Extra = extra.Count == 0 ? null : extra;
    }

    /// The place `widget` has while another block of its page has nothing to show, `order` counting down the page as it is then.
    /// Its own place stays as it is, for the page with that block. Null: no such place any more.
    public static void Lend(HomeWidget widget, HomePlace? lent, int order = 0)
    {
        Set(widget, LentField, lent is not { } p ? null
            : [widget.X, widget.W, widget.H, order, p.Own ? 1 : 0, p.X, p.W, p.H, p.LeftShift, p.RightShift, p.Remainder]);
        Set(widget, LentGivenField, lent is { } own ? Given(own, planned: false) : null);
    }

    public static (HomePlace Place, int Order)? Lent(HomeWidget widget)
    {
        Span<double> n = stackalloc double[11];
        if (!Edges(widget, n, LentField) || n[0] != widget.X || n[1] != widget.W || n[2] != widget.H) return null;
        var place = new HomePlace(widget.Identity, (int)n[5], (int)n[6], (int)n[7], n[4] == 1) { LeftShift = n[8], RightShift = n[9], Remainder = n[10] };
        return (Given(widget, place, LentGivenField), (int)n[3]);
    }

    /// A narrower window borrows only as much of a fine adjustment as necessary. The integer layout
    /// already meets the minimums; interpolating all offsets together keeps shared edges coincident.
    public static void FitWidths(List<HomePlace> places, HomeFit fit)
    {
        double share = 1;
        foreach (var p in places)
        {
            if (p.LeftShift <= p.RightShift) continue;
            double spare = HomeGrid.Wide(p.W, fit.Track) - fit.Spec(p.Key, p.W).Wide;
            share = Math.Min(share, Math.Max(0, spare) / ((p.LeftShift - p.RightShift) * fit.Track));
        }
        if (share >= 1 - Epsilon) return;
        for (int i = 0; i < places.Count; i++)
        {
            var p = places[i];
            places[i] = p with { LeftShift = p.LeftShift * share, RightShift = p.RightShift * share };
        }
    }

    /// Other blocks can meet at a seam once columns fold, a block is moved or hidden, or a hand size
    /// is reset. Keep refinements only where the two sides still describe the same boundary.
    public static bool Fits(IReadOnlyList<HomePlace> places, HomeFit fit) =>
        Tiles(places) && places.All(p => p.Width(fit.Track) > 0 && Modules(p) >= fit.Spec(p).Least);

    // The saved seams still describe a cut even if the current width calls for different heights.
    public static bool Tiles(IReadOnlyList<HomePlace> places)
    {
        var tops = new double[places.Count];
        var bottoms = new double[HomeGrid.Tracks];
        for (int i = 0; i < places.Count; i++)
        {
            var p = places[i];
            if (p.X < 0 || p.End > HomeGrid.Tracks || p.W < 1 || p.Height <= 0
                || p.W + p.RightShift <= p.LeftShift || p.X + p.LeftShift < -Epsilon || p.End + p.RightShift > HomeGrid.Tracks + Epsilon) return false;
            double top = tops[i] = bottoms[p.X];
            for (int t = p.X; t < p.End; t++)
            {
                if (Math.Abs(bottoms[t] - top) > Epsilon) return false;
                bottoms[t] = top + p.Height + HomeGrid.Gap;
            }
            for (int j = 0; j < i; j++)
            {
                var q = places[j];
                if (tops[j] + q.Height + HomeGrid.Gap <= top + Epsilon || top + p.Height + HomeGrid.Gap <= tops[j] + Epsilon) continue;
                if (q.End == p.X && Math.Abs(q.RightShift - p.LeftShift) > Epsilon
                    || p.End == q.X && Math.Abs(p.RightShift - q.LeftShift) > Epsilon) return false;
                if (q.End + q.RightShift > p.X + p.LeftShift + Epsilon
                    && p.End + p.RightShift > q.X + q.LeftShift + Epsilon) return false;
            }
        }
        return bottoms.All(y => Math.Abs(y - bottoms[0]) <= Epsilon);
    }

    public static List<HomePlace> Checked(List<HomePlace> places, HomeFit fit)
    {
        if (!places.Exists(p => p.Fine) || Fits(places, fit)) return places;
        // When a card leaves, an old shift may remain on just one side of its cut.
        // Repair that cut, not every other hand adjustment on the page.
        var tops = HomeCut.Tops(places);
        bool changed;
        do
        {
            changed = false;
            for (int i = 0; i < places.Count; i++)
                for (int j = 0; j < places.Count; j++)
                {
                    var a = places[i];
                    var b = places[j];
                    if (a.End != b.X || tops[i] + a.H <= tops[j] || tops[j] + b.H <= tops[i]
                        || Math.Abs(a.RightShift - b.LeftShift) <= Epsilon) continue;
                    places[i] = a with { RightShift = 0 };
                    places[j] = b with { LeftShift = 0 };
                    changed = true;
                }
        } while (changed);
        FitWidths(places, fit);
        if (Fits(places, fit)) return places;
        var flat = places.ConvertAll(p => p with { Remainder = 0 });
        if (Fits(flat, fit)) return flat;
        var columns = places.ConvertAll(p => p with { LeftShift = 0, RightShift = 0 });
        if (Fits(columns, fit)) return columns;
        return columns.ConvertAll(p => p with { Remainder = 0 });
    }
}
