using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The job the home's AI 작업 block is led by: the first one that waits for the user, its title large over the state, the tool
/// and when it began, with the block's one button in the accent. A click anywhere on it does what the button does.
internal static class JobLead
{
    /// The mark on its seat, and from the seat's start to the words.
    private const double Mark = 19, WordsAt = 50;

    /// From the lead's middle to those of the title and of the words under it, and between those words.
    private const double FromMiddle = 14, WordGap = 12;

    private static readonly Size Button = new(92, 36);
    private const double ButtonGap = 16;

    /// What it keeps as its words' room narrows: under `LargeLeast` the titles are the smaller ones, under `SeatLeast` the seat
    /// and the time are gone and the title is `SmallTitle`, under `ToolLeast` the tool too.
    private const double LargeLeast = 480, SeatLeast = 290, ToolLeast = 240;

    /// The title's size with two rows for the lead, with three, and with more. A longer one is made smaller before it is cut,
    /// down to the small one, and that to the least.
    private static readonly double[] LargeTitles = [24, 28, 32], Titles = [20, 22, 24];
    private const double SmallTitle = 18, LeastTitle = 16;

    public static string AnswerWords => Tr("답하기", "Answer");

    /// The row of `job` over `rows` rows of the block, whose words have the room `wide`. One with nowhere to go has no button.
    /// `ground`: the plane it lies on up to the plate's edges, which shows it as chosen or under the pointer.
    public static Row Of(JobItem job, double wide, int rows, SmoothBorder ground)
    {
        var p = Theme.P;
        double pad = LauncherSpace.RowPad, high = rows * Core.HomeGrid.Module, middle = high / 2;
        bool seated = wide >= SeatLeast;
        var row = new Row(job.Item, high) { CornerRadius = Radii.Row, Margin = default, Padding = default };
        var on = new Placed(wide + 2 * pad, high);
        FrameworkElement? seat = null, button = null;
        if (seated) seat = on.Put(AiMark.Tile(job.Item.Icon.Ai, Row.SeatSize, glyph: Mark), pad, middle - Row.SeatSize / 2, Row.SeatSize, Row.SeatSize);
        if (job.Item.Run is not null) button = on.Put(ActionButton.Step(AnswerWords, Button, true, () => row.Clicked?.Invoke()), pad + wide - Button.Width, middle - Button.Height / 2, Button.Width, Button.Height);
        double x = pad + (seated ? WordsAt : 0), room = pad + wide - (button is null ? 0 : Button.Width + ButtonGap) - x;
        double size = seated ? (wide >= LargeLeast ? LargeTitles : Titles)[Math.Clamp(rows - JobRows.LeadLeast, 0, Titles.Length - 1)] : SmallTitle;
        double whole = TextWidth.Of(job.Item.Title, size, Theme.Semi);
        if (whole > room) size = Math.Max(seated ? SmallTitle : LeastTitle, Math.Floor(size * room / whole));
        var title = on.Line(Theme.T(Core.Hangul.KeepAll(job.Item.Title), size, p.Text, Theme.Semi), x, middle - FromMiddle, room);
        on.Line(new InLine(WordGap, State(job), wide >= ToolLeast ? Said(job.Tool, p.TextFaint) : null, seated ? Said(job.Item.Accessory ?? "", p.TextFaint) : null), x, middle + FromMiddle, room);
        row.Cells.ColumnDefinitions.Clear(); // in the row's own cells, which are lit with it
        row.Cells.Children.Add(on);
        // the digit that runs it stands in the middle of the seat, or where there is none on the button
        var over = seat ?? button ?? title;
        var cap = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var at = over == seat ? new Rect(pad, middle - Row.SeatSize / 2, Row.SeatSize, Row.SeatSize) : new Rect(pad + wide - Button.Width, middle - Button.Height / 2, Button.Width, Button.Height);
        on.Put(cap, at.X - Row.CapLead, at.Y, at.Width + Row.CapLead, at.Height);
        (row.CapPlace, row.CapOver) = (cap, over);
        HomeCard.Dress(row, row.Cells, Brushes.Transparent, ground);
        return row;
    }

    /// The words under a job's title: whether it waits, and its tool.
    public static FrameworkElement Under(JobItem job) => new InLine(WordGap, State(job), Said(job.Tool, Theme.P.TextFaint));

    private static TextBlock State(JobItem job) => Said(job.Item.Subtitle ?? TaskTone.Approval, TaskTone.WaitingInk);

    private static TextBlock Said(string words, Brush ink) => Theme.T(words, Row.HomeRest, ink);
}
