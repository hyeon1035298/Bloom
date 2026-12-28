using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// How far a run of pages is: one short mark each, the selection bar lying down, the page shown in the accent. The accent
/// glides to the page gone to. The marks are narrower when there are many, so they end before what is beside them.
internal sealed class StepMarks : FrameworkElement
{
    private const double MostPitch = 22, Gap = 6, High = 3, Room = 240;

    private readonly MotionTrack glide = new();
    private Geometry? marks;
    private Brush lit = Brushes.Transparent, rest = Brushes.Transparent;
    private double pitch, away; // from one mark to the next, and how far the lit one still is from its place
    private int count, at = -1;

    public StepMarks()
    {
        Height = High;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Center;
        SnapsToDevicePixels = true;
    }

    /// `at` counts from 0. `still`: the lit mark is at its place at once.
    public void Show(int count, int at, Brush lit, Brush rest, bool still)
    {
        double from = this.at * pitch + away;
        bool moved = !still && this.at >= 0 && at != this.at && count == this.count;
        if (count != this.count) marks = null;
        (this.count, this.at, this.lit, this.rest) = (count, at, lit, rest);
        pitch = Math.Min(MostPitch, Math.Floor(Room / Math.Max(1, count)));
        Width = count * pitch - Gap;
        InvalidateVisual();
        if (moved) glide.Settle(this, from - at * pitch, Away, Motion.Quick);
        else if (!glide.Running) away = 0;
    }

    private void Away(double from)
    {
        away = from;
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        if (marks is null)
        {
            var row = new Rect[count];
            for (int i = 0; i < count; i++) row[i] = new Rect(i * pitch, 0, pitch - Gap, High);
            marks = StrokeRow.Shape(row, High / 2);
        }
        dc.DrawGeometry(rest, null, marks);
        dc.DrawRoundedRectangle(lit, null, new Rect(at * pitch + away, 0, pitch - Gap, High), High / 2, High / 2);
    }
}
