using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The PC's monitors as they stand on the desk, each with its taskbar, with the window to move drawn where a layout puts
/// it and a dashed outline where it is now. As large as its room allows; the monitors' names are under them.
internal sealed class MonitorPicture : Canvas
{
    /// Between two monitors, and what a name takes under one: the room over it and its line.
    private const double Gap = 16, NameAbove = 9, NameHigh = 18, NameSize = 13;

    private const double Bezel = 3, ScreenCorner = 11;

    /// A window's title bar with what is in it, its corner, and half the room between it and what it stands next to.
    private const double TitleHigh = 26, TitlePad = 9, TitleIcon = 14, TitleText = 12, PaneCorner = 8, PaneGap = 2.5;

    /// A window's edge line on both sides and nothing between them: one smaller is not drawn.
    private const double PaneLeast = 2;

    /// The title bar takes no more than this part of a low window; one lower than TitleLeast has no icon or name on it.
    private const double TitleShare = 0.3, TitleLeast = 20;

    /// The lines that stand for a window's contents, whatever they are: their height, their pitch, the empty edge round
    /// them, and each one's length as a part of the width (0: an empty line).
    private const double MarkHigh = 6, MarkPitch = 15, MarkSide = 14, MarkTop = 14;

    private static readonly double[] Marks = [0.34, 0.74, 0.62, 0.7, 0, 0.28, 0.66, 0.72, 0.44, 0, 0.31, 0.6];

    private LayoutScene? scene;
    private Layout? place;
    private FrameworkElement? icon;
    private MonitorFit fit = new([], 0, new Size());

    public MonitorPicture()
    {
        ClipToBounds = false;
        SnapsToDevicePixels = true;
    }

    /// The monitors of `scene` with its window at `place`; null: where it is now.
    public void Show(LayoutScene scene, Layout? place)
    {
        if (!ReferenceEquals(this.scene, scene))
        {
            Children.Clear();
            icon = scene.Icon is { } spec ? Icons.Build(spec, TitleIcon) : null;
            if (icon is not null) Children.Add(icon);
        }
        (this.scene, this.place) = (scene, place);
        InvalidateMeasure();
        InvalidateArrange();
        InvalidateVisual();
    }

    protected override Size MeasureOverride(Size room)
    {
        base.MeasureOverride(room);
        fit = scene is null || double.IsInfinity(room.Width) || double.IsInfinity(room.Height) ? new([], 0, new Size())
            : MonitorFit.Of(scene.Plan.Screens.Select(s => s.Bounds).ToList(), room, Gap, NameAbove + NameHigh);
        return fit.Size;
    }

    protected override Size ArrangeOverride(Size size)
    {
        if (icon is not null)
        {
            bool shown = Target() is { } to && TitleOf(to.Pane).Height >= TitleLeast;
            icon.Visibility = shown ? Visibility.Visible : Visibility.Hidden;
            if (shown)
            {
                var bar = TitleOf(Target()!.Value.Pane);
                SetLeft(icon, bar.X + TitlePad);
                SetTop(icon, Math.Round(bar.Y + (bar.Height - TitleIcon) / 2));
            }
        }
        return base.ArrangeOverride(size);
    }

    /// The monitor and the box of the window as it will stand (with no place to go to, as it stands now).
    private (int On, Rect Pane)? Target()
    {
        if (scene is not { App: not null, Plan: { Window: { } window } plan } || fit.Boxes.Count == 0) return null;
        var (on, box) = place is not null && plan.Goes(place) is { } to ? to : (window.On, window.Now);
        return box is { } at && PaneAt(on, at) is { } pane ? (on, pane) : null;
    }

    /// A box of the desktop on monitor `on`'s picture, a little in from the screen's edges and from its neighbours; null
    /// where the picture is too small for one.
    private Rect? PaneAt(int on, Rect box)
    {
        var work = OnScreen(on, scene!.Plan.Screens[on].Work);
        var real = scene.Plan.Screens[on].Work;
        var free = Rect.Inflate(work, -PaneGap, -PaneGap);
        if (free.IsEmpty) return null;
        double kx = free.Width / real.Width, ky = free.Height / real.Height;
        var pane = new Rect(free.X + (box.X - real.X) * kx, free.Y + (box.Y - real.Y) * ky, box.Width * kx, box.Height * ky);
        if (pane.Width < PaneLeast || pane.Height < PaneLeast) return null;
        return pane.Width > 4 * PaneGap && pane.Height > 4 * PaneGap ? Rect.Inflate(pane, -PaneGap, -PaneGap) : pane;
    }

    private Rect OnScreen(int on, Rect box)
    {
        var bounds = scene!.Plan.Screens[on].Bounds;
        var at = fit.Boxes[on];
        return new(at.X + (box.X - bounds.X) * fit.Scale, at.Y + (box.Y - bounds.Y) * fit.Scale, box.Width * fit.Scale, box.Height * fit.Scale);
    }

    private static Rect TitleOf(Rect pane) => new(pane.X, pane.Y, pane.Width, Math.Min(TitleHigh, pane.Height * TitleShare));

    protected override void OnRender(DrawingContext dc)
    {
        if (scene is null || fit.Boxes.Count == 0) return;
        var target = Target();
        for (int i = 0; i < fit.Boxes.Count; i++)
        {
            var box = fit.Boxes[i];
            Monitor(dc, i, box);
            var glass = Rect.Inflate(box, -Bezel, -Bezel);
            if (!glass.IsEmpty)
            {
                dc.PushClip(SmoothBorder.Shape(glass, new CornerRadius(ScreenCorner - Bezel)));
                if (place is not null && scene.Plan.Window is { Now: { } now } window && window.On == i && target is not null && PaneAt(i, now) is { } old && !Same(old, target.Value, i)) Ghost(dc, old);
                if (target is { } to && to.On == i) Pane(dc, to.Pane);
                dc.Pop();
            }
            string name = fit.Boxes.Count > 1 ? Tr($"모니터 {i + 1}", $"Monitor {i + 1}") : Tr("모니터", "Monitor");
            var words = Words(name, NameSize, target?.On == i ? Theme.P.Text : Theme.P.TextDim, double.PositiveInfinity);
            dc.DrawText(words, new Point(box.X + (box.Width - words.Width) / 2, box.Bottom + NameAbove + (NameHigh - words.Height) / 2));
        }
    }

    private static bool Same(Rect old, (int On, Rect Pane) to, int on) =>
        to.On == on && Math.Abs(old.X - to.Pane.X) < 1 && Math.Abs(old.Y - to.Pane.Y) < 1 && Math.Abs(old.Width - to.Pane.Width) < 1 && Math.Abs(old.Height - to.Pane.Height) < 1;

    private void Monitor(DrawingContext dc, int i, Rect box)
    {
        dc.DrawGeometry(Theme.P.ScreenFrame, null, SmoothBorder.Shape(box, new CornerRadius(ScreenCorner)));
        var glass = Rect.Inflate(box, -Bezel, -Bezel);
        if (glass.IsEmpty) return;
        var shape = SmoothBorder.Shape(glass, new CornerRadius(ScreenCorner - Bezel));
        dc.DrawGeometry(Theme.P.ScreenDesk, null, shape);
        // the taskbar is what the work area leaves of the screen, at whichever edge it is
        dc.DrawGeometry(Theme.P.ScreenBar, null, new CombinedGeometry(GeometryCombineMode.Exclude, shape, new RectangleGeometry(OnScreen(i, scene!.Plan.Screens[i].Work))));
    }

    private static readonly DashStyle Dash = MakeDash();

    private static DashStyle MakeDash()
    {
        var dash = new DashStyle([3, 2.5], 0);
        dash.Freeze();
        return dash;
    }

    /// Where the window is now.
    private void Ghost(DrawingContext dc, Rect box)
    {
        dc.DrawGeometry(Theme.P.GhostFill, null, SmoothBorder.Shape(box, new CornerRadius(PaneCorner)));
        dc.DrawGeometry(null, new Pen(Theme.P.GhostLine, 1) { DashStyle = Dash }, SmoothBorder.Shape(Rect.Inflate(box, -0.5, -0.5), new CornerRadius(PaneCorner), 0.5));
    }

    private void Pane(DrawingContext dc, Rect box)
    {
        var shape = SmoothBorder.Shape(box, new CornerRadius(Math.Min(PaneCorner, Math.Min(box.Width, box.Height) / 2)));
        var title = TitleOf(box);
        dc.PushClip(shape);
        dc.DrawRectangle(Theme.P.PaneBody, null, box);
        dc.DrawRectangle(Theme.P.PaneTitle, null, title);
        Contents(dc, new Rect(new Point(box.X + MarkSide, title.Bottom + MarkTop), new Point(Math.Max(box.X + MarkSide, box.Right - MarkSide), Math.Max(title.Bottom + MarkTop, box.Bottom - MarkTop))));
        dc.Pop();
        dc.DrawGeometry(null, new Pen(Theme.P.PaneLine, 1), SmoothBorder.Shape(Rect.Inflate(box, -0.5, -0.5), new CornerRadius(PaneCorner), 0.5));
        double from = title.X + TitlePad + TitleIcon + TitlePad, room = title.Right - TitlePad - from;
        if (title.Height < TitleLeast || room < TitleText || scene?.App is not { } app) return;
        var words = Words(app, TitleText, Theme.P.TextDim, room);
        dc.DrawText(words, new Point(from, title.Y + (title.Height - words.Height) / 2));
    }

    private static void Contents(DrawingContext dc, Rect room)
    {
        double y = room.Y;
        foreach (double wide in Marks)
        {
            if (y + MarkHigh > room.Bottom) return;
            if (wide > 0) dc.DrawRoundedRectangle(Theme.P.PaneMark, null, new Rect(room.X, y, room.Width * wide, MarkHigh), MarkHigh / 2, MarkHigh / 2);
            y += MarkPitch;
        }
    }

    private FormattedText Words(string text, double size, Brush ink, double room)
    {
        var words = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Theme.Sans, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, ink, null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip);
        if (double.IsInfinity(room)) return words;
        words.MaxTextWidth = room;
        words.MaxLineCount = 1;
        words.Trimming = TextTrimming.CharacterEllipsis;
        return words;
    }
}
