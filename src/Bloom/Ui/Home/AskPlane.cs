using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The prompt goes through the same selection and keyboard order as the recent chats below it.
internal static class AskPlane
{
    private const double Inset = 16, Words = 44, Mark = 17;

    public static HomeBody Lay(Section s, HomeSpot at)
    {
        int count = Math.Min(Math.Max(0, at.Rows - 2), s.Items.Count - 1);
        double high = count > 0 ? LabRow.WithRows : LabRow.Top;
        s.Items[0].Data = (Func<ResultItem, Row>)(item => Prompt(item, high));
        DayList.Column(s, 1, count + 1, at.Inner, true);
        return HomeBody.Of(count + 1, new DayRows(at, i => i == 0 ? DayRows.Line(0, 0, at.Inner, high)
            : DayRows.Line(0, LabRow.Top + (i - 1) * HomeGrid.Module, at.Inner)));
    }

    private static Row Prompt(ResultItem item, double height)
    {
        var row = new Row(item, height)
        {
            Background = Theme.P.Raised,
            Rest = Theme.P.Raised,
            CornerRadius = Radii.Raised,
            Cursor = Cursors.Hand,
            Padding = new Thickness(0, 0, Inset, 0),
        };
        row.Cells.ColumnDefinitions[0].Width = new GridLength(Inset);
        var logo = AiMark.Of(item.Icon.Ai, Mark);
        logo.HorizontalAlignment = HorizontalAlignment.Left;
        logo.VerticalAlignment = VerticalAlignment.Center;
        row.Add(logo, new GridLength(Words - Inset));
        row.Add(Theme.T(item.Title, DayList.Name, Theme.P.TextFaint), new GridLength(1, GridUnitType.Star));
        row.Add(Keys.Cap("Tab"), GridLength.Auto);
        return row;
    }
}
