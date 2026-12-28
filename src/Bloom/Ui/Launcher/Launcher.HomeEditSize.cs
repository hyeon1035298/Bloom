using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// An edge works on the page at the press, not on the last preview. The held page is never written or read back.
internal sealed partial class Launcher
{
    private sealed class EdgeDrag(HomeSheet sheet, string key, HomeEdge edge)
    {
        public readonly HomeSheet Sheet = sheet;
        public readonly HomePage From = sheet.Active;
        public readonly HomeFit Fit = sheet.Fit.Editing(sheet.Active);
        public readonly string Key = key;
        public readonly HomeEdge Edge = edge;
        public (int X, int Y, bool Near, bool Local) Step;
        public HomePage? Preview;
    }

    private EdgeDrag? stretch;

    private bool CanLower(BlockMark mark) => !mark.Block.Folded && chosen is { Part: false };
    private bool CanWiden(BlockMark mark) => CanLower(mark) && homeGrid.Sheet is { Folded: false };

    // A short list can have spare rows to meet a neighbour. A key takes one actual row off, not one of the spares.
    private static double PulledHeight(HomePlace place, HomeFit fit, double by, bool keyboard = false)
    {
        if (!Home.IsList(Home.KindKey(place.Key))) return place.H + by;
        int most = fit.Spec(place.Key, place.W).Highest;
        if (by < 0) return (keyboard ? Math.Min(most, place.H) : place.H) + by;
        return Math.Min(place.H + by, Math.Max(most, place.H));
    }

    private void StretchBy(HomeEdge edge, Vector by)
    {
        if (stretch is null)
        {
            if (ChosenBlock is not { } block || homeGrid.Sheet is not { } sheet || sheet.Active[block.Key] is null) return;
            ScrollGlide.End(scroll);
            stretch = new EdgeDrag(sheet, AtEdge(sheet, block.Key, edge), edge);
            FollowEdge(true);
            FoldDrawer(true, room: sheet.Box(block.Key).Height);
        }
        var drag = stretch;
        bool local = Keyboard.Modifiers.HasFlag(ModifierKeys.Alt);
        static int Snap(double x) => (int)Math.Round(x, MidpointRounding.AwayFromZero);
        int x = (edge & (HomeEdge.Side | HomeEdge.Left)) == 0 ? 0 : Snap(by.X / drag.Fit.Track);
        double y = (edge & (HomeEdge.Low | HomeEdge.Top)) == 0 ? 0 : by.Y / HomeGrid.Module;
        var step = (x, Snap(y), Math.Abs(y - Snap(y)) * HomeGrid.Module <= HomeLine.Near, local);
        if (drag.Step == step) return;
        drag.Step = step;
        var next = drag.From;
        HomeLine? line = null;
        if (x != 0 && !drag.Sheet.Folded)
            next = HomeSizing.Side(next, drag.Key, edge.HasFlag(HomeEdge.Side), x, drag.Fit, out line, local) ?? next;
        if (step.Item2 != 0)
            next = (edge.HasFlag(HomeEdge.Low)
                ? HomeSizing.Foot(next, drag.Key, PulledHeight(next[drag.Key]!.Value, drag.Fit, y), drag.Fit, out line, local)
                : HomeSizing.Head(next, drag.Key, PulledHeight(next[drag.Key]!.Value, drag.Fit, -y), drag.Fit, out line, local)) ?? next;
        drag.Preview = next.Same(drag.From) ? null : next;
        homeGrid.Preview(drag.Preview);
        if (editLayer is null) return;
        var at = homeGrid.PreviewBox(drag.Key);
        if (at.IsEmpty) return;
        editLayer.Held.Children.Clear();
        var place = next[drag.Key]!.Value;
        var label = EdgeWord(Tr($"{place.W}칸, {place.H}줄", $"{place.W} tracks, {place.H} rows"), false);
        var middle = homeGrid.TranslatePoint(new Point(at.Left + at.Width / 2, at.Top + at.Height / 2), list);
        Canvas.SetLeft(label, middle.X - label.DesiredSize.Width / 2);
        Canvas.SetTop(label, middle.Y - label.DesiredSize.Height / 2);
        var outline = editLayer.Outline;
        outline.Level = null;
        if (line is null) return;
        var origin = drag.Sheet.Origin;
        double track = drag.Sheet.Fit.Track, row = HomeGrid.Module;
        const double half = HomeGrid.Gap / 2;
        double pos = line.Upright ? (edge.HasFlag(HomeEdge.Side) ? at.Right + half : at.Left - half)
            : edge.HasFlag(HomeEdge.Low) ? at.Bottom + half : at.Top - half;
        double from = drag.Sheet.Folded ? at.Left : (line.Upright ? origin.Y + line.From * row : origin.X + line.From * track) - half;
        double to = drag.Sheet.Folded ? at.Right : (line.Upright ? origin.Y + line.To * row : origin.X + line.To * track) - half;
        var point = homeGrid.TranslatePoint(line.Upright ? new Point(pos, from) : new Point(from, pos), list);
        var rings = new List<Point>();
        foreach (string key in line.Keys)
        {
            var box = homeGrid.PreviewBox(key);
            if (box.IsEmpty) continue;
            void End(double edge)
            {
                var p = homeGrid.TranslatePoint(line.Upright ? new Point(pos, edge) : new Point(edge, pos), list);
                if (!rings.Contains(p)) rings.Add(p);
            }
            End(line.Upright ? box.Top - half : box.Left - half);
            End(line.Upright ? box.Bottom + half : box.Right + half);
        }
        outline.Rings = rings;
        outline.Level = new Rect(point, line.Upright ? new Size(1.5, to - from) : new Size(to - from, 1.5));
        if (line.Caught is not { } other) return;
        var name = NameOf(KeysOf(other));
        var note = EdgeWord(Tr($"{Hangul.And(name)} 나란함", $"Aligned with {name}"), true);
        var pointer = Mouse.GetPosition(list);
        Canvas.SetLeft(note, Math.Clamp(pointer.X + 24, 0, Math.Max(0, list.ActualWidth - note.DesiredSize.Width)));
        Canvas.SetTop(note, pointer.Y + 14);
    }

    private SmoothBorder EdgeWord(string words, bool accent)
    {
        var text = Theme.T(words, 12.5, accent ? Theme.P.AccentInk : Theme.P.Text, accent ? FontWeights.SemiBold : FontWeights.Normal);
        text.VerticalAlignment = VerticalAlignment.Center;
        var label = new SmoothBorder
        {
            Height = 26,
            Padding = new Thickness(10, 0, 10, 0),
            CornerRadius = Radii.Field,
            Child = text,
            Background = accent ? Theme.P.Accent : Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(accent ? 0 : 1),
        };
        label.Measure(new Size(double.PositiveInfinity, 26));
        editLayer!.Held.Children.Add(label);
        return label;
    }

    private void StretchDone(HomeEdge edge, bool kept)
    {
        if (stretch is not { } done) return;
        stretch = null;
        FollowEdge(false);
        homeGrid.Preview(null);
        if (editLayer is { } layer)
        {
            layer.Outline.Level = null;
            layer.Held.Children.Clear();
        }
        FoldDrawer(false);
        if (kept && done.Preview is { } page)
        {
            ChangePage(done.Sheet, ChosenBlock?.Key ?? done.Key, page.Rest(done.Fit));
            BringFromUnder(low: edge.HasFlag(HomeEdge.Low));
        }
        CatchUp();
    }

    private bool CancelStretch()
    {
        if (stretch is not { } s) return false;
        swallowUp = editLayer?.Outline.Dragging == true;
        editLayer?.Outline.Stop();
        StretchDone(s.Edge, false);
        return true;
    }

    private static List<Row> RowsIn(FrameworkElement box)
    {
        var found = new List<Row>();
        void Gather(DependencyObject at)
        {
            if (at is Row row) found.Add(row);
            else
                for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(at); i++) Gather(System.Windows.Media.VisualTreeHelper.GetChild(at, i));
        }
        Gather(box);
        return found;
    }

    public void StretchForQa(HomeEdge edge, Vector by, bool drop = true)
    {
        UpdateLayout();
        StretchBy(edge, by);
        if (drop) StretchDone(edge, true);
    }

    public HomeOutline? OutlineForQa => editLayer?.Outline;
}
