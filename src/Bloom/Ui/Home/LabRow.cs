using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shapes;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// One tool's input. Drop feedback belongs to the outline and seat, so it need not displace the rows below it.
internal sealed class LabRow : Grid
{
    public const double Top = 2 * HomeGrid.Module, WithRows = Top - 6;
    private const double Four = 520, Gap = 8, WithSeat = 220, Inset = 14, Size = 40, Words = 67;
    private readonly Rectangle line;
    private readonly SmoothBorder? seat;
    private readonly TextBlock? sign;

    public LabRow(ResultItem item, bool showSeat)
    {
        line = new Rectangle
        {
            Stroke = Theme.P.Track,
            StrokeThickness = 1,
            StrokeDashArray = [4, 3],
            RadiusX = Radii.Row.TopLeft,
            RadiusY = Radii.Row.TopLeft,
            IsHitTestVisible = false,
        };
        Children.Add(line);
        if (showSeat)
        {
            sign = Theme.Glyph(item.Icon.Glyph, 18, Theme.P.TileOff);
            seat = new SmoothBorder
            {
                Width = Size,
                Height = Size,
                Background = Theme.P.Tile,
                CornerRadius = Radii.Seat(Size),
                HorizontalAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(Inset, 0, 0, 0),
                Child = sign,
            };
            Children.Add(seat);
        }
        var words = new StackPanel { Margin = new Thickness(showSeat ? Words : Inset, 0, Inset, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Theme.T(item.Title, 14, Theme.P.Text));
        words.Children.Add(Theme.T(item.Subtitle ?? "", TextSize.Aside, Theme.P.TextFaint));
        Children.Add(words);
    }

    public void Light(bool on)
    {
        line.Stroke = on ? Theme.P.Accent : Theme.P.Track;
        if (seat is not null) seat.Background = on ? Theme.P.Accent : Theme.P.Tile;
        if (sign is not null) sign.Foreground = on ? Theme.P.AccentInk : Theme.P.TileOff;
    }

    /// The four start keys or one drop place, then as many recent jobs as fit. The keys fill what the jobs leave of the plate,
    /// as those of 명령 do.
    public static void Bind(Section s, int starts)
    {
        const int least = 2, usual = 4, usualAlone = 3, most = 7;
        bool one = starts == 1;
        double wide = one ? 128 : 192;
        s.Size = _ => s.Items.Count == starts ? HomeSpec.Between(least, usual, usualAlone, wide) : HomeSpec.Between(least, most, usual, wide);
        s.Lay = at =>
        {
            int jobs = Math.Min(Math.Max(0, at.Rows - least), s.Items.Count - starts);
            double rows = at.Body - jobs * HomeGrid.Module, top = jobs > 0 ? rows - (Top - WithRows) : rows;
            bool four = at.Inner >= Four;
            int columns = one ? 1 : four ? starts : 2;
            double across = (at.Inner + 2 * DayRows.Out + Gap) / columns;
            double down = (top + Gap) / (one || four ? 1 : 2);
            if (s.Items[0].Data is LabHomeBlocks.Drop drop)
                s.Items[0].Data = drop with { Height = top, Seat = at.Inner >= WithSeat };
            else
            {
                Func<ResultItem, Row> key = item => StartButton.Of(item, down - Gap, four, across - Gap);
                for (int i = 0; i < starts; i++) s.Items[i].Data = key;
            }
            DayList.Column(s, starts, starts + jobs, at.Inner, false);
            return HomeBody.Of(starts + jobs, new DayRows(at, i => i < starts
                ? new Rect(i % columns * across - DayRows.Out, i / columns * down, across - Gap, down - Gap)
                : DayRows.Line(0, rows + (i - starts) * HomeGrid.Module, at.Inner)));
        };
    }
}
