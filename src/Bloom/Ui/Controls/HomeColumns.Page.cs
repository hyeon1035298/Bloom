using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// All geometry, including that of rows which have not arrived yet, comes from the same sheet.
internal sealed partial class HomeColumns
{
    /// How much of the slot is seen while what is held would go on top of a block.
    private const double SlotFaint = 0.35;

    private HomePlan? planned; // the home as it would be with what is in the hand let go
    private double tallest; // … and how high it was at the most since that was taken
    private IReadOnlyList<string> held = []; // the blocks in the hand …
    private string? remaining; // … and the name under which a joined block stays there without the first of its parts
    private bool faint;

    /// The home as it would be, for as long as something of it is in the hand; null: as it is kept. The contents of the blocks stay
    /// as they were made. `aside`: what is held would go somewhere else than to its place. `way`: how far the hand went that pulls
    /// at it, since the last time.
    public void Preview(HomePlan? plan, bool aside = false, double way = 0)
    {
        if (Sheet is not { } sheet || plan == planned && aside == faint) return;
        pulled += way;
        double before = PageHeight(sheet);
        (planned, faint) = (plan, aside);
        tallest = plan is null && held.Count == 0 ? 0 : Math.Max(tallest, (plan?.High ?? 0) - HomeGrid.Gap);
        Refit(sheet, before);
    }

    /// The blocks `keys` are in the hand, and their places are slots; none: they are let go. `rest`: the name of the first one's
    /// block without it.
    public void Carry(IReadOnlyList<string> keys, string? rest = null)
    {
        if (Sheet is not { } sheet) return;
        double before = PageHeight(sheet);
        (held, remaining, planned, faint, tallest) = (keys, rest, null, false, 0);
        Refit(sheet, before);
        InvalidateVisual();
    }

    private void Refit(HomeSheet sheet, double before)
    {
        if (before != PageHeight(sheet)) InvalidateMeasure();
        else InvalidateArrange();
    }

    public HomePlan? Planned => planned;

    /// The name of block `key` in the home that is shown; null: it has no place there, or is in the hand.
    public string? PlaceName(string key) => InHand(key) || PreviewBox(NameOf(key)).IsEmpty ? null : NameOf(key);

    private bool InHand(string block) => remaining is null && held.Contains(block);

    private static HomeBlockView? ViewOf(FrameworkElement child) =>
        child is Grid { Children: [.., HomeBlockView view] } ? view : null;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Sheet is not { } sheet || held.Count == 0) return;
        int rows = HomeGrid.Room(RenderSize.Height) + 1;
        var dots = new List<Rect>((HomeGrid.Tracks + 1) * rows);
        for (int i = 0; i <= HomeGrid.Tracks; i++)
            for (int j = 0; j < rows; j++)
                dots.Add(new Rect(sheet.Origin.X + sheet.Fit.Track * i - HomeGrid.Gap / 2 - 1,
                    sheet.Origin.Y + HomeGrid.Module * j - HomeGrid.Gap / 2 - 1, 2, 2));
        dc.PushOpacity(0.7);
        StrokeRow.Draw(dc, Theme.P.TextFaint, dots, 1);
        dc.Pop();
    }

    public Rect PreviewBox(string key)
    {
        if (Sheet is not { } sheet) return Rect.Empty;
        if (planned is null) return sheet.Box(key);
        var rect = Previewed(key);
        return rect.IsEmpty ? rect : Rect.Offset(rect, sheet.Origin);
    }

    private Rect Previewed(string key) => planned?.Faces.GetValueOrDefault(key, Rect.Empty) ?? Rect.Empty;

    /// The place of the blocks `keys` in the home that is shown; none: they have none there.
    public Rect SlotOf(IReadOnlyList<string> keys) =>
        remaining is not null && planned is null ? Rect.Empty : keys.Aggregate(Rect.Empty, (all, key) => Rect.Union(all, PreviewBox(key)));

    /// What the block drawn as `key` is called in that home.
    private string NameOf(string key) => remaining is not null && planned is not null && key == held[0] ? remaining : key;

    // While something is held the home does not get lower, or the pointer could stand outside it without having moved.
    private double PageHeight(HomeSheet sheet) => Math.Max(sheet.Height, tallest + sheet.Origin.Y * 2);

    public HomeSheet? Sheet
    {
        get;
        set
        {
            if (ReferenceEquals(field, value)) return;
            bool moved = value is null || field is null || !ReferenceEquals(field.Frame, value.Frame);
            field = value;
            if (moved) InvalidateMeasure();
        }
    }

    private Size MeasurePage(HomeSheet sheet, Size available)
    {
        foreach (FrameworkElement c in InternalChildren)
        {
            var box = sheet.Box((string)c.Tag);
            if (box.IsEmpty) continue;
            c.Measure(ViewOf(c)?.Made ?? box.Size);
        }
        while (plates.Count < sheet.Shown.Places.Count)
        {
            var plate = new SmoothBorder { IsHitTestVisible = false };
            plates.Add(plate);
            AddVisualChild(plate);
        }
        lines.Measure(available);
        return new Size(sheet.Window.Width, PageHeight(sheet));
    }

    private Size ArrangePage(HomeSheet sheet, Size final)
    {
        List<Plate> under = [];
        List<Rect> between = [];
        shares.Clear();
        BeginGlide(final.Width);
        List<Plate> closing = [];
        List<Standing> standing = [];
        // A plate goes on from the block above. While the home is edited they need not come in the order they stand in.
        var children = InternalChildren.Cast<FrameworkElement>();
        foreach (var c in glides ? children.OrderBy(c => PreviewBox(NameOf((string)c.Tag)).Top) : children)
        {
            if (leaving.TryGetValue(c, out var shut))
            {
                if (Close(c, shut) is { } last) closing.Add(last);
                continue;
            }
            string key = (string)c.Tag;
            var place = PreviewBox(NameOf(key));
            if (InHand(key) || place.IsEmpty)
            {
                c.Opacity = 0;
                c.Arrange(sheet.Box(key));
                continue;
            }
            if (c.Opacity == 0) c.ClearValue(OpacityProperty);
            var seen = glides ? glide!.At(key, place, new Rect(place.X, place.Y, place.Width, 0)) : place;
            if (seen == place) landing.Remove(key);
            standing.Add(new Standing(c, place, seen, landing.Contains(key)));
            int above = under.FindLastIndex(p => Math.Abs(p.At.Left - place.Left) < Still && Math.Abs(p.At.Right - place.Right) < Still
                && Math.Abs(p.At.Bottom + HomeGrid.Gap - place.Top) < Still);
            if (above >= 0)
            {
                bool together = GetApart(c) == false;
                shares[c] = together;
                if (together)
                {
                    under[above].On.Add(key);
                    under[above] = under[above] with { At = Rect.Union(under[above].At, place) };
                    if (Math.Abs(seen.X - place.X) < Still) between.Add(HomePlate.Hairline(place, seen.Top - HomeGrid.Gap / 2));
                    continue;
                }
            }
            under.Add(new Plate(place, [key], seen));
        }
        StandAll(standing);
        foreach (var group in sheet.Groups)
        {
            var members = under.Where(p => p.On.Count == 1 && group.Contains((string)p.On[0])).ToList();
            if (members.Count != group.Length) continue;
            var hull = members.Select(p => p.At).Aggregate(Rect.Union);
            double area = members.Sum(p => (p.At.Width + HomeGrid.Gap) * (p.At.Height + HomeGrid.Gap));
            if (Math.Abs(area - (hull.Width + HomeGrid.Gap) * (hull.Height + HomeGrid.Gap)) > Still) continue;
            foreach (var member in members)
            {
                var a = member.At;
                if (a.Right < hull.Right - Still)
                    between.Add(new Rect(a.Right + HomeGrid.Gap / 2, a.Top + 8, 1, Math.Max(0, a.Height - 16)));
                if (a.Bottom < hull.Bottom - Still)
                    between.Add(new Rect(a.Left + 8, a.Bottom + HomeGrid.Gap / 2, Math.Max(0, a.Width - 16), 1));
                under.Remove(member);
            }
            under.Add(new Plate(hull, [.. group], hull));
        }
        under.AddRange(closing); // a plate it shared with others is theirs
        var at = SeenPlates(under);
        if (glides) glide!.End();
        allPlates = at.Aggregate(Rect.Empty, Rect.Union);
        foreach (FrameworkElement child in InternalChildren)
            if (child is Grid { Children: [HomeBlockView view] })
                view.Round(CornersOf(child));
        for (int i = 0; i < plates.Count; i++)
        {
            var box = i < at.Count ? at[i] : default;
            var plate = plates[i];
            var face = i < at.Count ? sheet.Surface((string)under[i].On[0]) : HomeSurface.Card;
            // In the liquid style, information shares the page. Keep a user's tint and the
            // boundary of a block being moved; changing styles never rewrites its surface.
            plate.Background = HomeSheet.Bare(face) ? null : Theme.P.Card;
            plate.CornerRadius = HomePlate.Corners(box, allPlates);
            if (face == HomeSurface.Tint)
            {
                plate.Child ??= new SmoothBorder { Background = Theme.P.AccentSoft };
                ((SmoothBorder)plate.Child).CornerRadius = plate.CornerRadius;
            }
            else if (plate.Child is not null) plate.Child = null;
            plate.Measure(box.Size);
            plate.Arrange(box);
        }
        lines.Show(between, SlotOf(held), faint ? SlotFaint : 1);
        lines.Arrange(new Rect(final));
        return final;
    }
}
