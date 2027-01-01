using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The words over a card of the settings: a group's title and a note about it. They stand side by side while both fit on one
/// line in the room there is, else, and where the note has lines of its own, the note goes under the title. The two ways are one measure of the same two elements, so a
/// window made wider or narrower moves them by itself.
internal sealed class HeadWords : Panel
{
    /// The room between the title and a note beside it, and over one under it.
    private const double Beside = 12, Under = 2;

    private readonly UIElement title;
    private readonly TextBlock note;
    private bool stacked;

    public HeadWords(UIElement title, TextBlock note)
    {
        (this.title, this.note) = (title, note);
        note.TextWrapping = TextWrapping.Wrap;
        VerticalAlignment = VerticalAlignment.Center;
        Children.Add(title);
        Children.Add(note);
    }

    protected override Size MeasureOverride(Size room)
    {
        title.Measure(room);
        note.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Size a = title.DesiredSize, b = note.DesiredSize;
        stacked = a.Width + Beside + b.Width > room.Width || note.Text.Contains('\n');
        if (!stacked) return new Size(a.Width + Beside + b.Width, Math.Max(a.Height, b.Height));
        note.Measure(new Size(room.Width, double.PositiveInfinity));
        b = note.DesiredSize;
        return new Size(Math.Max(a.Width, b.Width), a.Height + Under + b.Height);
    }

    protected override Size ArrangeOverride(Size size)
    {
        Size a = title.DesiredSize, b = note.DesiredSize;
        if (stacked)
        {
            title.Arrange(new Rect(0, 0, size.Width, a.Height));
            note.Arrange(new Rect(0, a.Height + Under, size.Width, b.Height));
            return size;
        }
        title.Arrange(new Rect(0, (size.Height - a.Height) / 2, a.Width, a.Height));
        note.Arrange(new Rect(a.Width + Beside, (size.Height - b.Height) / 2, Math.Max(b.Width, size.Width - a.Width - Beside), b.Height));
        return size;
    }
}
