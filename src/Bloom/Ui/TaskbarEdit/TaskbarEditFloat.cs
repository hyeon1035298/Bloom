using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Addons;
using Bloom.App;

namespace Bloom.Ui;

/// The floating piece 작업표시줄 꾸미기's card is: a notice's look (FloatCard) in a window as large as what it holds and the
/// room its shadow needs, placed in screen pixels on the taskbar's monitor. A press on it gives it the keyboard; the keys
/// that are the whole editing's go to `keys`.
internal abstract class TaskbarEditFloat : TaskbarEditPane
{
    /// Between it and the taskbar and the screen's sides (DIP).
    private const double Gap = 12;

    /// The least room round the card.
    private const double Room = 10;

    private readonly Grid root = new() { LayoutTransform = Theme.Zoom };
    private readonly SmoothBorder card;

    protected TaskbarEditFloat(Thickness padding, Func<Key, ModifierKeys, bool> keys) : base(takesKeys: true, overTaskbar: false)
    {
        card = new SmoothBorder { Padding = padding, Role = () => Radii.Panel, Margin = new Thickness(Margins) };
        FloatCard.Follow(card);
        root.Children.Add(card);
        Content = root;
        PreviewKeyDown += (_, e) =>
        {
            // Committing or cancelling a syllable is not applying or reverting the whole folder name.
            if (e.Key == Key.ImeProcessed && e.OriginalSource is TextBox) return;
            e.Handled = keys(Hotkeys.Pressed(e), Keyboard.Modifiers);
        };
    }

    private static double Margins => Room + FloatCard.Extra(Room);

    protected UIElement? Held
    {
        get => card.Child;
        set => card.Child = value;
    }

    /// How wide it is (its own DIP, before Bloom's size).
    protected double Across
    {
        get => card.Width;
        set => card.Width = value;
    }

    /// How large it is without its shadow's room (screen pixels).
    protected Size Need(double scale)
    {
        root.UpdateLayout(); // new lines deep inside reach the root this way: measured as large as before, it would keep the old size
        root.InvalidateMeasure();
        root.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        double k = scale * Theme.Scale;
        return new Size(Math.Ceiling((card.DesiredSize.Width - 2 * Margins) * k), Math.Ceiling((card.DesiredSize.Height - 2 * Margins) * k));
    }

    /// Puts it there (screen pixels, without its shadow's room).
    protected void Lay(Rect at, double scale)
    {
        double m = Margins * scale * Theme.Scale;
        PlaceAt(new Int32Rect((int)Math.Round(at.X - m), (int)Math.Round(at.Y - m), (int)Math.Ceiling(at.Width + 2 * m), (int)Math.Ceiling(at.Height + 2 * m)));
    }

    /// QA: it as a picture, and the room round it in that for its shadow.
    internal FrameworkElement ViewForQa => root;

    internal static double MarginForQa => Margins;

    /// Where the taskbar's monitor has room: under or over a taskbar along the top or bottom, beside one at a side.
    protected static Rect Free(TaskbarLayout l)
    {
        var whole = MonitorOf(l.Bounds).whole;
        var b = l.Bounds;
        double gap = Gap * l.Scale, left = whole.X + gap, top = whole.Y + gap, right = whole.X + whole.Width - gap, bottom = whole.Y + whole.Height - gap;
        switch (l.Edge)
        {
            case 1:
                top = b.Y + b.Height + gap;
                break;
            case 3:
                left = b.X + b.Width + gap;
                break;
            case 4:
                right = b.X - gap;
                break;
            default:
                bottom = b.Y - gap;
                break;
        }
        return new Rect(new Point(left, top), new Point(Math.Max(left + 1, right), Math.Max(top + 1, bottom)));
    }
}
