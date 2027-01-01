using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// One AI account on the home, whatever is drawn of it: every limit in its tooltip, and of several pages the next one at a
/// click. Its Tag is the account's id. `draw`: what it shows, made anew for another page.
internal sealed class UsageCard : Decorator
{
    /// The middle of the line with its name, where its place is no lower than that line needs.
    private const double First = 18;

    /// How far its plate in the hand goes past what is on it. One whose edge is the gauge has its room inside.
    private const double Past = 8;

    private readonly Func<Placed> draw;
    private readonly bool edged;
    private SmoothBorder? plate;

    public UsageCard(UsageFace face, Func<Placed> draw)
    {
        (Says, this.draw, edged) = (face.Says, draw, face.Shape == UsageShape.Edge);
        (Tag, ToolTip) = (Says.Id, Says.Tip);
        Show();
        face.Hand?.Attach(this);
        if (Says.Pages.Count < 2) return;
        Cursor = Cursors.Hand;
        MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Turn();
        };
    }

    public UsageSays Says { get; }

    /// The next page of its limits, or the one before it.
    public void Turn(int by = 1)
    {
        if (Says.Pages.Count < 2) return;
        Says.Turn(by);
        Show();
    }

    private void Show()
    {
        var shows = draw();
        shows.Background = Brushes.Transparent; // a press between the words is one on the account too
        Child = shows;
    }

    /// In the hand: over the others, on a plate that keeps their words from showing through.
    public bool Lifted
    {
        set
        {
            Panel.SetZIndex(this, value ? 1 : 0);
            var shows = (Placed)Child;
            if (plate is not null) shows.Take(plate);
            plate = null;
            if (!value) return;
            double past = edged ? 0 : Past;
            plate = new SmoothBorder { Background = Theme.P.Lifted, BorderBrush = Theme.P.PopupLine, BorderThickness = new Thickness(1), CornerRadius = Radii.Raised, IsHitTestVisible = false };
            plate.Lift(10, 3, 0.3);
            Panel.SetZIndex(plate, -1);
            shows.Put(plate, -past, -past, ActualWidth + 2 * past, ActualHeight + 2 * past);
        }
    }

    /// A list row leaves the space between the name and its measured figure to the edit tools.
    internal readonly record struct ToolLine(double From, double To, double Middle);

    private ToolLine? Line => (Child as Placed)?.Tag as ToolLine?;

    /// The room its name has on its line; without a name there, all of the line at its mark.
    public ToolLine NameLine
    {
        get
        {
            var shows = (Placed)Child;
            if (shows.Children.OfType<InLine>().FirstOrDefault(l => l.Tag == UsageFace.NameTag) is not { } name) return Line ?? new(0, ActualWidth, First);
            var room = shows.RoomOf(name);
            return new(room.Left, room.Right, room.Top);
        }
    }

    public double ToolRoom => Line is { } line ? line.To - line.From : double.PositiveInfinity;

    public Rect ToolsAt(Rect card, Size tools)
    {
        var line = Line;
        double right = card.Left + (line?.To ?? card.Width), middle = line?.Middle ?? Math.Min(First, card.Height / 2);
        return new(Math.Max(card.Left, right - tools.Width), card.Top + Math.Max(0, middle - tools.Height / 2), tools.Width, tools.Height);
    }
}
