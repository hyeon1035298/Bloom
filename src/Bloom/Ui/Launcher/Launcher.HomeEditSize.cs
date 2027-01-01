using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Core;

namespace Bloom.Ui;

/// The gaps between the blocks and the edges of the chosen one: under the pointer, in the hand and let go. What they are is in
/// HomeGrips, what they do in HomeStretch, which is asked once for every frame.
internal sealed partial class Launcher
{
    /// How long the pointer stays on a gap until that is marked: on its way across the home it marks none.
    private const int PointedMs = 90;

    /// A size is told so far inside the corner that moves, there under the heading, and steps along the line past what is written in
    /// the block. A word beside the pointer is so far from that.
    private const double SizeBeside = 12, SizeEnds = 10, SizeStep = 12, SizeClear = 4, WordBeside = 24, WordBelow = 14;

    /// The line of the home `sheet` at `grip`, in the hand.
    private sealed class LineHold(object by, Func<Point> hand, Point from, HomeSheet sheet, HomeGrip grip) : InHand(by, hand, from)
    {
        public readonly HomeSheet Sheet = sheet;
        public readonly HomeStretch Line = new(grip);
        public Point? Last; // where the hand was in the frame before, and since when …
        public double Since; // … it has been there, in seconds
        public bool Free;
        public readonly IReadOnlyList<(IReadOnlyList<string> Keys, bool Left, bool Top)> Told =
            grip.Told(new Point((from.X - sheet.Origin.X + HomeGrid.Gap / 2) / sheet.Fit.Track, from.Y - sheet.Origin.Y + HomeGrid.Gap / 2));
        public readonly List<SmoothBorder> Sizes = [];
        public readonly List<double> Along = []; // how far each stands from its corner
        public SmoothBorder? Note;
        public string? Met; // the block the note names
    }

    private HomeGrips? grips; // of the home as it is drawn
    private HomeGrip? pointed; // under the pointer …
    private bool pointedLong; // … for so long that it is marked
    private readonly DispatcherTimer pointedFor = new() { Interval = TimeSpan.FromMilliseconds(PointedMs) };

    /// Whether the edges of the chosen block can be pulled: not those of one part of it, nor of one that shows just its heading.
    private bool HasEdges => ChosenBlock is { Folded: false } && chosen is { Part: false };

    private IReadOnlyList<string> EdgesOf => !HasEdges ? [] : ChosenPlate ?? [ChosenBlock!.Key];

    private HomeGrips? Grips => tried is not null || homeGrid.Sheet is not { Seen: { Root: not null } seen } sheet ? null
        : grips?.Plan == seen ? grips : grips = new HomeGrips(seen, sides: !sheet.Folded);

    /// What a press at `p` of the layer takes besides a block. One that is still on its way is taken where it is seen.
    private HomeGrip? GripAt(Point p, bool touch = false)
    {
        if (Busy || Grips is not { } there || homeGrid.Sheet is not { } sheet || GlidingAt(p) is not null) return null;
        return there.At(list.TranslatePoint(p, homeGrid) - sheet.Origin, EdgesOf, touch);
    }

    private BlockMark? GlidingAt(Point p)
    {
        const double inside = 4;
        return homeGrid.Gliding ? marks.FindLast(m => homeGrid.Ahead(m.Box).Length > 1 && Rect.Inflate(BoxIn(m.Box), -inside, -inside).Contains(p)) : null;
    }

    private static Cursor CursorOf(HomeGrip grip) => !grip.Across ? Cursors.SizeNS : grip.Down ? Cursors.SizeNWSE : Cursors.SizeWE;

    private void WireLines(HomeEditLayer layer)
    {
        layer.MouseMove += (_, e) =>
        {
            if (!Busy && e.StylusDevice is null) PointLine(e.OriginalSource == layer ? GripAt(e.GetPosition(layer)) : null);
        };
        layer.MouseLeave += (_, _) => PointLine(null);
    }

    /// The pointer is over `grip`, or over none.
    private void PointLine(HomeGrip? grip)
    {
        if (HeldLine is not null || (grip is null ? pointed is null : grip.Same(pointed))) return;
        pointedFor.Stop();
        (pointed, pointedLong) = (grip, false);
        if (grip is not null) pointedFor.Start();
        ShowLines();
    }

    private void PointedLong()
    {
        pointedFor.Stop();
        if (pointed is null || editLayer is null) return;
        pointedLong = true;
        editLayer.Lines.Come(slowly: true);
        ShowLines();
    }

    private void ShowLines()
    {
        PlaceLines();
        PlaceOutline(updateName: false);
        ShowEditHint();
    }

    private void ShowTaken()
    {
        pointedFor.Stop();
        (pointed, pointedLong) = (null, false);
        editLayer!.Lines.Come(slowly: false);
        ShowLines();
    }

    /// The line goes to where the hand is now.
    private void PullLine()
    {
        if (HeldLine is not { } s) return;
        var p = s.Hand();
        bool free = Keyboard.Modifiers.HasFlag(ModifierKeys.Control);
        if (s.Last == p && s.Free == free) return;
        if (!s.Moved)
        {
            if (!Drags(p - s.From)) return;
            s.Moved = true;
            ShowTools(false, keepOutline: s.Line.Grip.Own.Count > 0);
            FoldDrawer(true, room: scroll.ViewportHeight);
        }
        var way = p - (s.Last ?? s.From);
        (s.Last, s.Since, s.Free) = (p, Motion.Time, free);
        if (s.Line.Grip.Down) edgeScroll.Follow(scroll, EdgeScroll.Depth(homeGrid.TranslatePoint(p, scroll).Y, scroll.ViewportHeight), PullLine);
        homeGrid.Preview(s.Line.Pull(p - s.From, free), way: HomeMagnet.Faster * Math.Max(Math.Abs(way.X), Math.Abs(way.Y)));
        ShowEditHint();
        TellSizes(s, p);
    }

    /// The sizes on both sides of the line, or that of the one it belongs to, and the name of the block it lies in line with.
    private void TellSizes(LineHold s, Point p)
    {
        var toList = homeGrid.TransformToAncestor(list);
        for (int i = 0; i < s.Told.Count; i++)
        {
            var (keys, left, top) = s.Told[i];
            var box = keys.Select(homeGrid.PreviewBox).Aggregate(Rect.Union);
            string words = $"{box.Width:0.#} × {box.Height:0.#}";
            if (s.Sizes.Count == i)
            {
                s.Sizes.Add(EdgeWord(words, false));
                s.Along.Add(0);
            }
            var size = s.Sizes[i];
            if (size.Child is TextBlock said && said.Text != words)
            {
                said.Text = words;
                size.Measure(new Size(double.PositiveInfinity, size.Height));
            }
            double from = box.Left + SizeBeside, to = Math.Max(from, box.Right - SizeBeside - size.DesiredSize.Width), y = box.Bottom - SizeEnds - size.DesiredSize.Height;
            if (top && s.Sheet.Head(keys[0]) is var head)
            {
                double under = box.Top + (head == HomeHead.None ? SizeEnds : new HomeSpot(box.Width, 0, head).Top);
                // One that shows no more than its heading has room only past the title.
                if (under <= y) y = under;
                else if (marks.Find(m => m.Block.Key == keys[0]) is { } mark && TitleOf(mark with { Head = HeadIn(mark.Box) }) is { IsEmpty: false } title)
                    from = Math.Min(to, title.Right - toList.Transform(default).X + SizeBeside);
            }
            Rect At(double along) => new(new Point(left ? from + along : to - along, y), size.DesiredSize);
            var written = keys.SelectMany(WrittenIn).ToList();
            bool Free(double along) => written.TrueForAll(w => !w.IntersectsWith(Rect.Inflate(At(along), SizeClear, SizeClear)));
            // It stays where it is for as long as it can: what is written changes with the size.
            if (s.Along[i] > to - from || !Free(s.Along[i]))
                s.Along[i] = Enumerable.Range(0, (int)((to - from) / SizeStep) + 1).Select(n => n * SizeStep).Where(Free).FirstOrDefault();
            StandWord(size, toList.Transform(At(s.Along[i]).TopLeft));
        }
        if (s.Met != s.Line.Met?.Key)
        {
            if (s.Note is { } old) editLayer!.Held.Children.Remove(old);
            s.Met = s.Line.Met?.Key;
            string? name = s.Met is null ? null : NameOf(KeysOf(s.Met));
            s.Note = name is null ? null : EdgeWord(Tr($"{Hangul.And(name)} 나란함", $"Aligned with {name}"), true);
        }
        if (s.Note is { } note) StandWord(note, toList.Transform(p) + new Vector(WordBeside, WordBelow));
    }

    private readonly ConditionalWeakTable<HomeBlockView, Rect[]> written = []; // … on it, by what is made for one size

    /// Where words and signs stand on block `key` at the place it has in the home that is shown.
    private IEnumerable<Rect> WrittenIn(string key)
    {
        if (homeGrid.Children.OfType<Grid>().FirstOrDefault(c => (string)c.Tag == key) is not { Children: [.., HomeBlockView view] }) return [];
        var at = (Vector)homeGrid.PreviewBox(key).TopLeft;
        return written.GetValue(view, v => [.. Leaves(v).Select(e => e.TransformToAncestor(v).TransformBounds(new Rect(e.RenderSize)))]).Select(r => Rect.Offset(r, at));

        static IEnumerable<FrameworkElement> Leaves(Visual of)
        {
            int parts = VisualTreeHelper.GetChildrenCount(of);
            if (parts == 0) return of is FrameworkElement { IsVisible: true, ActualWidth: > 0, ActualHeight: > 0 } leaf and not (Shape or Panel) ? [leaf] : [];
            return Enumerable.Range(0, parts).Select(i => VisualTreeHelper.GetChild(of, i)).OfType<Visual>().SelectMany(Leaves);
        }
    }

    private void StandWord(SmoothBorder word, Point at)
    {
        Canvas.SetLeft(word, Math.Clamp(at.X, 0, Math.Max(0, list.ActualWidth - word.DesiredSize.Width)));
        Canvas.SetTop(word, Math.Clamp(at.Y, 0, Math.Max(0, list.ActualHeight - word.DesiredSize.Height)));
    }

    private SmoothBorder EdgeWord(string words, bool accent)
    {
        var text = Theme.T(words, TextSize.Aside, accent ? Theme.P.AccentInk : Theme.P.Text, accent ? FontWeights.SemiBold : FontWeights.Normal);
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

    /// The marks of the line under the pointer or in the hand, where the blocks have come to stand.
    private void PlaceLines()
    {
        if (editLayer is null) return;
        if (HeldBlock is { Over: { } top })
        {
            editLayer.Lines.Show(new HomeLineMarks.Marks([.. marks.Where(m => m.Block.Key == top).Select(m => OutlineOf(m.Box))], null, null, null));
            return;
        }
        var line = HeldLine?.Line;
        if ((line?.Grip ?? (pointedLong ? pointed : null)) is not { } grip || homeGrid.Sheet is not { } sheet)
        {
            editLayer.Lines.Show(null);
            return;
        }
        var plan = line?.Plan ?? grip.Start;
        double track = plan.Fit.Track;
        // The one whose edge it is has its own outline.
        var keys = grip.Own.Count > 0 ? [] : grip.Near.ToHashSet();
        if (line is not null) keys.UnionWith(plan.Boxes.Keys.Where(k => !grip.Own.Contains(k) && Changed(plan.Faces[k], grip.Start.Faces[k])));
        editLayer.Lines.Show(new HomeLineMarks.Marks(
            [.. marks.Where(m => keys.Contains(m.Block.Key)).Select(m => OutlineOf(m.Box)).Where(o => !o.At.IsEmpty)],
            grip.Own.Count > 0 ? null : !grip.Across ? HomeLineMarks.Grip.Level : grip.Down ? HomeLineMarks.Grip.Crossing : HomeLineMarks.Grip.Upright,
            grip.Own.Count > 0 ? null : Middle(),
            line?.Met is not { } met ? null : met.Upright ? (At(met.At, met.From), At(met.At, met.To)) : (At(met.From, met.At), At(met.To, met.At))));

        static bool Changed(Rect now, Rect was) => Math.Abs(now.Width - was.Width) > .5 || Math.Abs(now.Height - was.Height) > .5;

        Point At(double x, double y) => homeGrid.TranslatePoint(new Point(x * track - HomeGrid.Gap / 2, y - HomeGrid.Gap / 2) + sheet.Origin, list);

        Point Middle()
        {
            var level = grip.Level.Select(s => s.In(plan)).ToArray();
            var upright = grip.Upright.Select(s => s.In(plan)).ToArray();
            return At(upright.Length > 0 ? upright[0].Left : (level.Min(l => l.Left) + level.Max(l => l.Right)) / 2,
                level.Length > 0 ? level[0].Top : (upright.Min(l => l.Top) + upright.Max(l => l.Bottom)) / 2);
        }
    }

    /// What letting the line go where it is does; null: nothing.
    private Action? PutLine(LineHold s)
    {
        PullLine();
        if (!s.Moved) return null;
        return () =>
        {
            bool own = s.Line.Grip.Own.Count > 0;
            ChangeHome(s.Sheet, own ? ChosenBlock?.Key : null, s.Line.Plan);
            if (own) BringFromUnder(low: s.Line.Grip.Down);
        };
    }

    private void Unpull(LineHold s)
    {
        editLayer!.Held.Children.Clear();
        if (s.Moved)
        {
            ShowTools(true);
            homeGrid.Preview(null);
            FoldDrawer(false);
        }
        ShowLines();
    }

    /// QA and tests: what a press at `at` takes, a point of the home in dip from its first block, moved on `by`.
    public bool PullForQa(Point at, Vector by, bool drop = true)
    {
        if (inHand is { GivenUp: true }) LetGo(); // after Esc the button came up
        if (HeldLine is null) UpdateLayout();
        if (homeGrid.Sheet is not { } sheet) return false;
        if (HeldLine is null)
        {
            if (GripAt(homeGrid.TranslatePoint(at + sheet.Origin, list)) is not { } grip) return false;
            pulledForQa = at + sheet.Origin;
            Take(new LineHold(editLayer!, () => pulledForQa, pulledForQa, sheet, grip));
        }
        pulledForQa = at + sheet.Origin + by;
        PullLine();
        if (drop) LetGo();
        return true;
    }

    /// The same for the edges of the chosen block: `x` and `y` are how far across it the press is, from 0 to 1.
    public bool PullEdgeForQa(double x, double y, Vector by, bool drop = true)
    {
        const double inside = 8;
        if (homeGrid.Sheet is not { Seen: { } seen } || EdgesOf is not { Count: > 0 } keys) return false;
        var box = keys.Select(k => (HeldLine?.Line.Grip.Start ?? seen).Faces[k]).Aggregate(Rect.Union);
        box.Inflate(-inside, -inside);
        return PullForQa(new Point(box.Left + box.Width * x, box.Top + box.Height * y), by, drop);
    }

    /// QA: the pointer over the same point, long enough for its marks.
    public void PointForQa(Point? at)
    {
        PointLine(at is { } p && homeGrid.Sheet is { } sheet ? GripAt(homeGrid.TranslatePoint(p + sheet.Origin, list)) : null);
        PointedLong();
    }

    private Point pulledForQa;

    public (HomeOutline Outline, HomeLineMarks Lines)? MarksForQa => editLayer is { } layer ? (layer.Outline, layer.Lines) : null;
}
