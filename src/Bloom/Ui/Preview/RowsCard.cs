using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// What is inside a chosen result, as rows on one card: an app's files, a folder's, the latest clips.
internal sealed class RowsCard : SmoothBorder
{
    /// Round the rows, whose planes stand inside the card.
    private const double Pad = 6;

    /// `pressed` and `menu`: a row was clicked, or clicked with the right button; `made`: each row, for what keeps them.
    public RowsCard(IEnumerable<ResultItem> items, Action<ResultItem> pressed, Action<ResultItem> menu, Action<Row>? made = null)
    {
        Role = () => Radii.Raised;
        Background = NoteCard.Plane;
        Padding = new Thickness(Pad);
        var lines = new StackPanel();
        foreach (var item in items)
        {
            var row = Row.Result(item, Row.HomeHeight, icon: item.Icon != IconSpec.None);
            row.Margin = new Thickness(0);
            // by the item the row has when it is clicked: a kept row is given this moment's
            row.Clicked = () => Tell(row, pressed);
            row.RightClicked = () => Tell(row, menu);
            made?.Invoke(row);
            lines.Children.Add(row);
        }
        Child = lines;
    }

    private static void Tell(Row row, Action<ResultItem> how)
    {
        if (row.Item is { } item) how(item);
    }
}
