using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Addons;
using Bloom.Search;

namespace Bloom.Ui;

/// 작업표시줄 꾸미기's outlines: a see-through window over the taskbar (or the island) as long as the monitor's edge. It
/// takes every press on the taskbar's pill, so nothing opens, and draws an outline round the part under the pointer and
/// the one being changed, where PillTaskbar last told they are. The latter has a − at its corner when it can be taken
/// off. What is between or beside the pills stays Windows'. An island's item can be dragged to another end of the edge
/// (IslandPads).
internal sealed class TaskbarOutlines : TaskbarEditPane
{
    /// The window's room past the taskbar for an outline round the pill itself (DIP), and how far out that outline is.
    private const double Room = 8, Out = 3;

    private const double Thick = 2, Thin = 1.25;

    /// How far a press moves before it is a drag (DIP).
    private const double Slop = 6;

    private readonly Canvas canvas = new();
    private readonly List<SmoothBorder> catches = new(); // the pills, or the islands: what takes the pointer
    private readonly List<SmoothBorder> chosen = new(); // the parts that have its id and name
    private readonly SmoothBorder hover = Outline();
    private readonly IslandPads pads = new();
    private readonly InvokeBorder minus;

    /// A button over each part for a screen reader, which reads no outline: nothing to see, and the pointer goes past it.
    private readonly Canvas named = new() { IsHitTestVisible = false };
    private readonly Dictionary<(string id, string name), string> names = new();

    private readonly Func<double> corner;
    private readonly Func<TaskbarPart, string> nameOf;
    private readonly Func<string, bool> comesOff;
    private TaskbarLayout? layout;
    private Int32Rect at;
    private TaskbarPart? over, held, off; // `off`: the one the − takes off
    private Point pressedAt;
    private bool dragging;
    private string pickedId = "", pickedName = "";

    /// A part was pressed.
    public event Action<TaskbarPart>? Pressed;

    /// The − of the part being changed was pressed.
    public event Action<TaskbarPart>? Removed;

    /// An island's item was dragged to that end of the edge.
    public event Action<TaskbarPart, IslandPlace>? Moved;

    /// `corner`: the pill's corner radius now (DIP). `nameOf`: a part's name in words. `comesOff`: whether the part with
    /// that id can be taken off.
    public TaskbarOutlines(Func<double> corner, Func<TaskbarPart, string> nameOf, Func<string, bool> comesOff) : base(takesKeys: false, overTaskbar: true)
    {
        this.corner = corner;
        this.nameOf = nameOf;
        this.comesOff = comesOff;
        minus = Minus();
        canvas.Children.Add(pads);
        canvas.Children.Add(hover);
        canvas.Children.Add(named);
        canvas.Children.Add(minus);
        Panel.SetZIndex(minus, 1); // over the outlines, which are added as they are needed
        Content = canvas;
        canvas.MouseMove += (_, e) => Over(e.GetPosition(canvas));
        canvas.MouseLeave += (_, _) =>
        {
            if (held is not null) return;
            over = null;
            Draw();
        };
        canvas.MouseLeftButtonDown += (_, e) =>
        {
            pressedAt = e.GetPosition(canvas);
            held = Under(pressedAt);
            if (held is not null) canvas.CaptureMouse();
            e.Handled = true;
        };
        canvas.MouseLeftButtonUp += (_, e) =>
        {
            LetGo(e.GetPosition(canvas), true);
            e.Handled = true;
        };
        canvas.LostMouseCapture += (_, _) => LetGo(default, false);
    }

    /// The taskbar's parts moved: the outlines go with them.
    public void Show(TaskbarLayout now)
    {
        bool same = ReferenceEquals(layout, now);
        if (!same && held is not null && !dragging) LetGo(default, false);
        layout = now;
        var to = Strip(now);
        if (to != at)
        {
            at = to;
            PlaceAt(to);
            same = false;
        }
        if (!same) Announce(now);
        // the part the pointer was on may be somewhere else now
        if (over is not null && held is null && canvas.IsMouseOver) over = Under(Mouse.GetPosition(canvas));
        Draw();
    }

    /// The taskbar went away for a moment: nothing to outline until it tells again.
    public void Blank()
    {
        if (layout is { } l) Show(l with { There = false });
    }

    /// The part being changed; "" for none.
    public void Choose(string id, string name)
    {
        pickedId = id;
        pickedName = name;
        Draw();
    }

    /// The buttons over the parts, made anew: a part comes before what lies on it.
    private void Announce(TaskbarLayout now)
    {
        named.Children.Clear();
        if (!now.There) return;
        foreach (var part in now.Parts.OrderBy(p => Holds(p.Id) ? 0 : 1))
        {
            if (part.Id == "page.disabled") continue;
            var b = new InvokeBorder(() =>
            {
                if (ReferenceEquals(layout, now)) Pressed?.Invoke(part);
            });
            // an app's name is read from a file, and a drag of a slider moves the parts many times
            if (!names.TryGetValue((part.Id, part.Name), out string? name)) names[(part.Id, part.Name)] = name = nameOf(part);
            AutomationProperties.SetName(b, name);
            Lay(b, part, 0);
            named.Children.Add(b);
        }
    }

    /// The monitor's edge from end to end, as deep as the parts and the room round them, kept on that monitor.
    private static Int32Rect Strip(TaskbarLayout l)
    {
        var whole = MonitorOf(l.Bounds).whole;
        int room = (int)Math.Ceiling(Room * l.Scale);
        var b = l.Bounds;
        if (l.Upright)
        {
            int left = Math.Max(whole.X, b.X - room), right = Math.Min(whole.X + whole.Width, b.X + b.Width + room);
            return new Int32Rect(left, whole.Y, Math.Max(1, right - left), whole.Height);
        }
        int top = Math.Max(whole.Y, b.Y - room), bottom = Math.Min(whole.Y + whole.Height, b.Y + b.Height + room);
        return new Int32Rect(whole.X, top, whole.Width, Math.Max(1, bottom - top));
    }

    private double Scale => layout?.Scale ?? 1;

    private void Over(Point p)
    {
        if (held is { } part)
        {
            if (!dragging && layout is { View: TaskbarView.Island } && !Holds(part.Id) && (p - pressedAt).Length > Slop) dragging = true;
            if (dragging) pads.Point(PlaceAlong(p));
            if (dragging && !pads.IsVisible) Draw();
            return;
        }
        var now = minus.IsMouseOver ? null : Under(p);
        if (now == over) return;
        over = now;
        Draw();
    }

    /// The press ended there (`done`), or was taken away.
    private void LetGo(Point p, bool done)
    {
        if (held is not { } part) return;
        bool dragged = dragging;
        held = null;
        dragging = false;
        canvas.ReleaseMouseCapture();
        over = done ? Under(p) : null;
        Draw();
        if (!done) return;
        if (dragged) Moved?.Invoke(part, PlaceAlong(p));
        else if (over == part) Pressed?.Invoke(part);
    }

    /// The third of the edge a point is in.
    private IslandPlace PlaceAlong(Point p)
    {
        double along = layout is { Upright: true } ? p.Y / Math.Max(1, canvas.ActualHeight) : p.X / Math.Max(1, canvas.ActualWidth);
        return along < 1 / 3.0 ? IslandPlace.Start : along < 2 / 3.0 ? IslandPlace.Center : IslandPlace.End;
    }

    private TaskbarPart? Under(Point p) => layout is { There: true } l &&
        l.At(at.X + p.X * Scale, at.Y + p.Y * Scale) is { Id: not "page.disabled" } part ? part : null;

    /// A pill or an island: what the other parts lie on.
    private static bool Holds(string id) => id == "bar" || id.StartsWith("island", StringComparison.Ordinal);

    private void Draw()
    {
        bool there = layout is { There: true };
        var holders = there ? layout!.Parts.Where(p => Holds(p.Id)).ToList() : [];
        Pool(catches, holders.Count, () => new SmoothBorder { Background = Catch, Cursor = Cursors.Hand }, below: true);
        for (int i = 0; i < holders.Count; i++) Lay(catches[i], holders[i], 0);
        var picked = there && pickedId.Length > 0 ? layout!.Parts.Where(p => p.Id == pickedId && (pickedName.Length == 0 || p.Name == pickedName)).ToList() : [];
        Pool(chosen, picked.Count, Outline, below: false);
        for (int i = 0; i < picked.Count; i++) Mark(chosen[i], picked[i], true);
        bool show = there && over is { } o && !picked.Contains(o) && !dragging;
        hover.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (show) Mark(hover, over!.Value, false);
        off = picked.Count > 0 && !dragging && comesOff(pickedId) ? picked[^1] : null;
        minus.Visibility = off is null ? Visibility.Collapsed : Visibility.Visible;
        if (off is { } part) LayMinus(part);
        pads.Visibility = dragging ? Visibility.Visible : Visibility.Collapsed;
        if (dragging) pads.Lay(layout!, at, held!.Value);
    }

    private InvokeBorder Minus()
    {
        void Take()
        {
            if (off is { } part) Removed?.Invoke(part);
        }
        var b = new InvokeBorder(Take) { Width = TaskbarEditMark.Across, Height = TaskbarEditMark.Across, Child = new TaskbarEditMark(G.Minus), Background = Brushes.Transparent, Cursor = Cursors.Hand, Visibility = Visibility.Collapsed };
        b.MouseLeftButtonDown += (_, e) => e.Handled = true; // no press on the part under it
        b.MouseLeftButtonUp += (_, e) =>
        {
            Take();
            e.Handled = true;
        };
        return b;
    }

    private void LayMinus(TaskbarPart part)
    {
        Rect Box(TaskbarPart p) => new((p.Rect.X - at.X) / Scale, (p.Rect.Y - at.Y) / Scale, p.Rect.Width / Scale, p.Rect.Height / Scale);
        var to = TaskbarEditPlace.Minus(Box(part), layout!.Parts.Where(p => !Holds(p.Id) && p != part).Select(Box), new Rect(0, 0, at.Width / Scale, at.Height / Scale), TaskbarEditMark.Across);
        Canvas.SetLeft(minus, to.X);
        Canvas.SetTop(minus, to.Y);
        string name = nameOf(part);
        AutomationProperties.SetName(minus, Tr($"{name} 빼기", $"Remove {name}"));
    }

    /// `n` of the borders shown, made as they are needed, the rest hidden.
    private void Pool(List<SmoothBorder> pool, int n, Func<SmoothBorder> make, bool below)
    {
        while (pool.Count < n)
        {
            var b = make();
            pool.Add(b);
            if (below) canvas.Children.Insert(0, b);
            else canvas.Children.Add(b);
        }
        for (int i = 0; i < pool.Count; i++) pool[i].Visibility = i < n ? Visibility.Visible : Visibility.Collapsed;
    }

    private void Mark(SmoothBorder ring, TaskbarPart p, bool on)
    {
        bool holds = Holds(p.Id);
        var ink = Theme.P.Accent.Color;
        ring.BorderBrush = new SolidColorBrush(on ? ink : Color.FromArgb(0xB0, ink.R, ink.G, ink.B));
        ring.BorderThickness = new Thickness(on ? Thick : Thin);
        // round a whole pill the line alone: a fill would lie over everything on it
        ring.Background = holds ? null : new SolidColorBrush(Color.FromArgb(on ? (byte)0x2E : (byte)0x16, ink.R, ink.G, ink.B));
        Lay(ring, p, holds ? Out : 0);
    }

    /// Puts `b` over a part, `grow` past it on each side, with the corners the part has.
    private void Lay(SmoothBorder b, TaskbarPart p, double grow)
    {
        double k = Scale, w = p.Rect.Width / k + 2 * grow, h = p.Rect.Height / k + 2 * grow;
        Canvas.SetLeft(b, (p.Rect.X - at.X) / k - grow);
        Canvas.SetTop(b, (p.Rect.Y - at.Y) / k - grow);
        b.Width = w;
        b.Height = h;
        b.CornerRadius = Corners(p, Math.Min(w, h), grow);
    }

    private CornerRadius Corners(TaskbarPart p, double small, double grow)
    {
        if (p.Id == "bar") return new CornerRadius(Math.Min(small / 2, corner() + grow));
        double r = Math.Min(small / 2, Holds(p.Id) ? 12 : 8);
        return Holds(p.Id) ? IslandPads.Hanging(layout!.Edge, r) : new CornerRadius(r);
    }

    /// QA: the outlines as a picture, and where they lie (screen pixels).
    internal (FrameworkElement view, Int32Rect at) ViewForQa => (canvas, at);

    private static SmoothBorder Outline() => new() { IsHitTestVisible = false, Visibility = Visibility.Collapsed };

    /// All but see-through: a layered window's fully clear pixels let the pointer through to the taskbar.
    private static readonly Brush Catch = Frozen(Color.FromArgb(1, 0x80, 0x80, 0x80));

    private static SolidColorBrush Frozen(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
