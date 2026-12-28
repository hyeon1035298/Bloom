using System;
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

    private readonly Func<Placed> draw;

    public UsageCard(UsageSays says, Func<Placed> draw)
    {
        (this.draw, Tag, ToolTip) = (draw, says.Id, says.Tip);
        Show();
        if (says.Pages.Count < 2) return;
        Cursor = Cursors.Hand;
        MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            says.Turn();
            Show();
        };
    }

    private void Show()
    {
        var shows = draw();
        shows.Background = Brushes.Transparent; // a press between the words is one on the account too
        Child = shows;
    }

    /// A list row leaves the space between the name and its measured figure to the edit tools.
    internal readonly record struct ToolLine(double From, double To, double Middle);

    private ToolLine? Line => (Child as Placed)?.Tag as ToolLine?;

    public double ToolRoom => Line is { } line ? line.To - line.From : double.PositiveInfinity;

    public Rect ToolsAt(Rect card, Size tools)
    {
        var line = Line;
        double right = card.Left + (line?.To ?? card.Width), middle = line?.Middle ?? Math.Min(First, card.Height / 2);
        return new(Math.Max(card.Left, right - tools.Width), card.Top + Math.Max(0, middle - tools.Height / 2), tools.Width, tools.Height);
    }
}
