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
    private HomeFrame? preview;
    public HomeFrame? PreviewFrame => preview ?? Sheet?.Frame;
    private string? lifted, remaining, underneath;
    private IReadOnlyList<string>? liftedGroup;

    /// Open a place on the solved page without making its contents again. Between places only the picture
    /// of the block in the hand moves. An edge changes the clip of a block, not its measure.
    public void Preview(HomePage? page, string? key = null, string? rest = null, IReadOnlyList<string>? group = null, string? layer = null, HomeFit? shared = null)
    {
        if (Sheet is not { } sheet) return;
        double before = PageHeight(sheet);
        bool grid = preview is not null || lifted is not null;
        underneath = layer;
        (lifted, remaining, liftedGroup) = (key, rest, group);
        preview = page?.Tree is not { } tree ? null : shared is not null ? shared.Frame(page)
            : sheet.Folded ? sheet.Fit.Frame(page) : HomeFrame.Of(tree, page.Places, sheet.Fit.Track);
        if (grid != (preview is not null || lifted is not null)) InvalidateVisual();
        if (before != PageHeight(sheet)) InvalidateMeasure();
        else InvalidateArrange();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Sheet is not { } sheet || preview is null && lifted is null) return;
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
        if (preview is null) return sheet.Box(key);
        var rect = preview.BoxOf(key);
        return rect.IsEmpty ? rect : Rect.Offset(rect, sheet.Origin);
    }

    private double PageHeight(HomeSheet sheet) => preview is null ? sheet.Height : Math.Max(sheet.Height, preview.Box.Height + sheet.Origin.Y * 2);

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
            c.Measure(box.Size);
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
        foreach (FrameworkElement c in InternalChildren)
        {
            string key = (string)c.Tag;
            var place = PreviewBox(key == lifted && remaining is not null ? remaining : key);
            if (key == lifted && remaining is null || liftedGroup?.Contains(key) == true || place.IsEmpty)
            {
                c.Opacity = 0;
                c.Arrange(sheet.Box(key));
                continue;
            }
            if (c.Opacity == 0) c.ClearValue(OpacityProperty);
            var seen = glides ? glide!.At(key, place, new Rect(place.X, place.Y, place.Width, 0)) : place;
            var made = sheet.Box(key);
            Stand(c, new Rect(place.Location, made.Size), seen);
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
            plate.Background = face == HomeSurface.Clear ? null : Theme.P.Card;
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
        var target = lifted is null ? Rect.Empty : PreviewBox(underneath ?? lifted);
        if (liftedGroup is { Count: > 1 })
            foreach (string key in liftedGroup) target.Union(PreviewBox(key));
        lines.Show(between, target, PreviewBox(HomeSizing.Free));
        lines.Arrange(new Rect(final));
        return final;
    }
}
