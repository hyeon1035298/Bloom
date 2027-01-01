using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A single action on the whole plate. It stays a result row for Enter, Alt and the action panel.
internal static class BigButton
{
    private const double Small = 36, Large = 48, WithDetail = 150, BodyLeft = 16, CaptionLeft = 18, Foot = 13;
    private const double LowSign = 17, Sign = 22, LowWords = 50, Words = 78;

    public static HomeBody Lay(ResultItem item, HomeSpot at, bool on)
    {
        double high = HomeGrid.High(at.Rows + 1);
        item.Data = (Func<ResultItem, Row>)(i => Face(i, at, on, high));
        var rows = new DayRows(at, _ => new Rect(-LauncherSpace.RowPad, 0, at.Wide, high))
        {
            Margin = new Thickness(0, (int)at.Head * HomeGrid.Module, 0, 0),
        };
        return HomeBody.Filling(1, rows);
    }

    private static Row Face(ResultItem item, HomeSpot at, bool on, double high)
    {
        var row = new Row(item, high) { Padding = default, ToolTip = item.Title, Cursor = Cursors.Hand, CornerRadius = Radii.Card };
        bool low = at.Rows == 1, tall = at.Rows >= 3;
        double size = low ? Small : Large, mark = low ? LowSign : Sign, left = low ? HomeSpot.Side : BodyLeft;
        bool alone = !tall && at.Wide < Words + 40;
        var seat = new SmoothBorder
        {
            Width = size,
            Height = size,
            Background = on ? Theme.P.Accent : Theme.P.Tile,
            CornerRadius = Radii.Seat(size),
            HorizontalAlignment = alone ? HorizontalAlignment.Center : HorizontalAlignment.Left,
            VerticalAlignment = tall ? VerticalAlignment.Top : VerticalAlignment.Center,
            Margin = new Thickness(alone ? 0 : left, tall ? 14 : 0, 0, 0),
            Child = BareIcon.Boxed(item.Icon, mark, mark, on ? Theme.P.AccentInk : Theme.P.TileOff),
        };
        var body = new Grid();
        body.Children.Add(seat);
        if (!alone)
        {
            var words = new StackPanel
            {
                VerticalAlignment = tall ? VerticalAlignment.Bottom : VerticalAlignment.Center,
                Margin = new Thickness(tall ? CaptionLeft : low ? HomeSpot.Side + LowWords : Words, 0, BodyLeft, tall ? Foot : 0),
            };
            var title = Theme.T(item.Title, low ? 15 : 17, Theme.P.Text, Theme.Semi);
            title.Height = low ? 20 : 24;
            words.Children.Add(title);
            if (at.Inner >= WithDetail && item.Subtitle is { Length: > 0 } text)
            {
                var tail = Theme.T(text, TextSize.Aside, Theme.P.TextFaint);
                tail.Height = 18;
                words.Children.Add(tail);
            }
            body.Children.Add(words);
        }
        var caps = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 8, 8, 0) };
        row.CapPlace = caps;
        body.Children.Add(caps);
        HomeCard.Dress(row, body, Brushes.Transparent);
        return row;
    }
}
