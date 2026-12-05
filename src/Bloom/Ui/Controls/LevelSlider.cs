using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloom.Ui;

/// A value along a thin track (settings): the track filled up to it, a round knob, the value written beside it.
/// A press on the track puts the knob there and dragging moves it (Moved, every change); letting go keeps it (Picked).
/// 이슬: a fainter track and a larger plain light knob on a soft shade, no accent in it.
internal sealed class LevelSlider : StackPanel, IStyled
{
    private const double TrackWidth = 150, DefaultKnob = 16, DewKnob = 20;
    private readonly int min, max;
    private readonly Func<int, string> label;
    private readonly TextBlock text;
    private readonly Border fill, rail;
    private readonly Grid knob, track;
    private readonly Ellipse face, dot, shade;
    private readonly List<(Border mark, int at)> marks = new();
    private double KnobSize => knob.Width;
    private bool dragging;
    public int Value { get; private set; }
    public event Action<int>? Moved, Picked;

    public LevelSlider(int value, int min, int max, Func<int, string> label)
    {
        this.min = min;
        this.max = max;
        this.label = label;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        text = Theme.T("", 12, Theme.P.TextDim, Theme.Medium, false);
        text.Width = 38;
        text.TextAlignment = TextAlignment.Right;
        text.Margin = new Thickness(0, 0, 10, 0);
        Children.Add(text);
        track = new Grid { Width = TrackWidth, Height = 22, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        rail = new Border { Height = 4, CornerRadius = Radii.Control(2, 4), Background = Theme.P.Track, VerticalAlignment = VerticalAlignment.Center };
        track.Children.Add(rail);
        fill = new Border { Height = 4, CornerRadius = Radii.Control(2, 4), Background = Theme.P.Accent, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
        track.Children.Add(fill);
        // a raised disc with the accent in its middle (이슬: plain, on a shade 1 px lower)
        knob = new Grid { Width = DefaultKnob, Height = DefaultKnob, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        shade = new Ellipse { Margin = new Thickness(0, 1, 0, -1), Fill = Theme.P.Dew.KnobShade };
        face = new Ellipse { Fill = Theme.P.Raised, Stroke = Theme.P.Line, StrokeThickness = 1 };
        dot = new Ellipse { Width = 8, Height = 8, Fill = Theme.P.Accent };
        knob.Children.Add(shade);
        knob.Children.Add(face);
        knob.Children.Add(dot);
        track.Children.Add(knob);
        Children.Add(track);
        track.MouseLeftButtonDown += (_, e) =>
        {
            dragging = track.CaptureMouse(); // without the capture no release would end it
            Follow(e);
            if (!dragging) Picked?.Invoke(Value);
            e.Handled = true;
        };
        track.MouseMove += (_, e) =>
        {
            if (dragging && e.LeftButton == MouseButtonState.Pressed) Follow(e);
        };
        track.MouseLeftButtonUp += (_, e) =>
        {
            track.ReleaseMouseCapture(); // LostMouseCapture keeps it
            e.Handled = true;
        };
        track.LostMouseCapture += (_, _) =>
        {
            if (!dragging) return;
            dragging = false;
            Picked?.Invoke(Value);
        };
        Value = Math.Clamp(value, min, max);
        Restyle();
    }

    /// The style changed while it is shown (and at first): the track and knob drawn in it, the knob and the marks
    /// placed for its size.
    public void Restyle()
    {
        bool dew = UiStyle.Dew;
        rail.Background = dew ? Theme.P.Dew.Thin : Theme.P.Track;
        knob.Width = knob.Height = dew ? DewKnob : DefaultKnob;
        dot.Visibility = dew ? Visibility.Collapsed : Visibility.Visible;
        shade.Visibility = dew ? Visibility.Visible : Visibility.Collapsed;
        face.Fill = dew ? Theme.P.Dew.Knob : Theme.P.Raised;
        face.Stroke = dew ? null : Theme.P.Line;
        foreach (var (mark, at) in marks) mark.Margin = new Thickness(MarkX(at) - 1, 0, 0, 0);
        Show(Value);
    }

    private double MarkX(int v) => (TrackWidth - KnobSize) * (Math.Clamp(v, min, max) - min) / Math.Max(1, max - min) + KnobSize / 2;

    /// A thin upright mark on the track at `v` (where a reading is now, beside the value being set).
    public void Mark(int v)
    {
        double x = MarkX(v);
        var mark = new Border
        {
            Width = 2,
            Height = 14,
            CornerRadius = new CornerRadius(1),
            Background = Theme.P.Text,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(x - 1, 0, 0, 0),
            IsHitTestVisible = false,
        };
        track.Children.Insert(2, mark);
        marks.Add((mark, v));
    }

    /// Moves it by `delta` (←→ on the row) and returns where it went.
    public int Step(int delta)
    {
        Show(Math.Clamp(Value + delta, min, max));
        return Value;
    }

    private void Follow(MouseEventArgs e)
    {
        // a slider its page dropped while it was dragged has no place on screen: the pointer would read as its start
        if (PresentationSource.FromVisual(track) is null) return;
        double share = Math.Clamp((e.GetPosition(track).X - KnobSize / 2) / (TrackWidth - KnobSize), 0, 1);
        int v = min + (int)Math.Round(share * (max - min));
        if (v == Value) return;
        Show(v);
        Moved?.Invoke(v);
    }

    private void Show(int v)
    {
        Value = v;
        double x = (TrackWidth - KnobSize) * (v - min) / Math.Max(1, max - min);
        knob.Margin = new Thickness(x, 0, 0, 0);
        fill.Width = x + KnobSize / 2;
        text.Text = label(v);
    }
}
