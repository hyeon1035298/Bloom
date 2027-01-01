using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// A place of the window layout as a row of the launcher's list: a small picture of it (PlacePicture) with its name
/// under it, on a plane while it is chosen or under the pointer. Laid out by PlaceGroups, not down the list.
internal static partial class PlaceTile
{
    // Ten columns across the four groups, on one line in the full-width launcher.
    public const double Width = 114, Height = 101;

    /// Between one line of tiles and the next.
    public const double LineGap = 2;

    /// From the tile's edge to its picture, and from the picture to the name.
    public const double Inset = 6;

    private const double PictureTop = 7, NameTop = 7, NameHeight = 16;

    /// The row for a layout's item (a ResultItem's Data).
    public static Row Make(ResultItem item, bool? onTop = null)
    {
        var place = WindowLayout.Find(item.Id);
        var picture = new PlacePicture(place) { Margin = new Thickness(Inset, PictureTop, Inset, NameTop) };
        var name = Theme.T(place?.TileName ?? item.Title, 12, Theme.P.TextDim);
        name.Height = NameHeight;
        name.HorizontalAlignment = HorizontalAlignment.Center;
        var both = new StackPanel();
        if (onTop is { } on)
        {
            var toggle = new Switch(on) { HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
            both.Children.Add(new Grid { Children = { picture, toggle } });
        }
        else both.Children.Add(picture);
        both.Children.Add(name);
        var number = new ContentControl { Focusable = false, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 12, 11, 0) };
        var content = new Grid();
        content.Children.Add(both);
        content.Children.Add(number);
        var row = new Row(item, Height)
        {
            Width = Width,
            CornerRadius = Radii.Row,
            Margin = new Thickness(0, 0, 0, LineGap),
            Padding = new Thickness(0),
            Child = content,
            Cursor = Cursors.Hand,
            ToolTip = item.Title,
        };
        AutomationProperties.SetName(row, item.Title);
        if (onTop is not null) AutomationProperties.SetItemStatus(row, item.Accessory);
        row.OwnLook = chosen =>
        {
            row.Background = chosen ? Theme.P.Selected : row.IsMouseOver ? Theme.P.Hover : Brushes.Transparent;
            name.Foreground = chosen ? Theme.P.Text : Theme.P.TextDim;
            picture.Chosen = chosen;
        };
        row.OwnNumber = digit => number.Content = digit is { } d ? NumberCap(d) : null;
        return row;
    }

    /// The digit's key cap on the window's own ground: a cap's fill is thin, and the picture under it may be dark or light.
    private static SmoothBorder NumberCap(int digit)
    {
        var cap = Keys.Cap(digit.ToString(System.Globalization.CultureInfo.InvariantCulture));
        cap.Margin = new Thickness(0);
        return new SmoothBorder { Background = Theme.P.Solid, CornerRadius = Radii.Key, Child = cap };
    }
}
