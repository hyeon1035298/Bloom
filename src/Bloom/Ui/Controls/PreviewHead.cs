using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// The head of a preview: what is chosen, large (its icon on a tile, its name, a faint line about it), with its main step
/// at the far right. In a narrow pane where the name would have little room beside it, the step goes under them. A name
/// longer than the room it has is cut and shown whole in its tooltip; without an icon beside it, it first goes on two
/// smaller lines.
internal sealed class PreviewHead : Grid
{
    /// Between the tile, the words and the button; over the button under them.
    private const double Gap = 14, Above = 12;

    /// The words keep the button beside them while they have this much, or as much as the name needs.
    private const double LeastWords = 200;

    /// The name's size and line; on two lines, each one's.
    private const double NameSize = 22, NameLine = 26;
    private const double SmallName = 16, SmallNameLine = 20;

    private readonly TextBlock name;
    private readonly FrameworkElement? icon, primary;
    private double whole; // the name's width on one line

    /// `icon`: made for a tile of Icons.HeadTile (Icons.OnTile, AiMark.Tile), null where the thing itself shows large
    /// under it (an emoji); `primary`: ActionButton.Primary.
    public PreviewHead(FrameworkElement? icon, string title, string? about, FrameworkElement? primary)
    {
        (this.icon, this.primary) = (icon, primary);
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto, MinHeight = Icons.HeadTile });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        if (icon is not null) Children.Add(icon);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(icon is null ? 0 : Gap, 0, 0, 0) };
        name = Theme.Title(Core.Hangul.KeepAll(title), NameSize, Theme.P.Text);
        name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        name.LineHeight = NameLine;
        name.ToolTip = title;
        words.Children.Add(name);
        if (about is { Length: > 0 })
        {
            var line = Theme.T(about, 13, Theme.P.TextFaint);
            line.ToolTip = about;
            words.Children.Add(line);
        }
        SetColumn(words, 1);
        Children.Add(words);
        if (primary is null) return;
        primary.SetResourceReference(VisibilityProperty, ActionPanel.ResultHints);
        primary.VerticalAlignment = VerticalAlignment.Center;
        Beside(true);
        Children.Add(primary);
    }

    public PreviewHead(IconSpec icon, string title, string? about, FrameworkElement? primary) : this(Icons.OnTile(icon, Icons.HeadTile), title, about, primary)
    {
    }

    /// The button at the end of the words' line, or under it at the left.
    private void Beside(bool beside)
    {
        if (primary is null) return;
        primary.Margin = beside ? new Thickness(Gap, 0, 0, 0) : new Thickness(0, Above, 0, 0);
        primary.HorizontalAlignment = beside ? HorizontalAlignment.Right : HorizontalAlignment.Left;
        SetRow(primary, beside ? 0 : 1);
        SetColumn(primary, beside ? 2 : 0);
        SetColumnSpan(primary, beside ? 1 : 3);
    }

    protected override Size MeasureOverride(Size constraint)
    {
        var free = new Size(double.PositiveInfinity, double.PositiveInfinity);
        if (whole == 0)
        {
            name.Measure(free);
            whole = name.DesiredSize.Width;
        }
        double room = constraint.Width - (icon is null ? 0 : Icons.HeadTile + Gap);
        if (primary is not null)
        {
            primary.Measure(free);
            double left = room - (primary.DesiredSize.Width - primary.Margin.Left) - Gap;
            bool beside = left >= Math.Min(whole, LeastWords);
            Beside(beside);
            if (beside) room = left;
        }
        if (icon is null)
        {
            bool two = whole > room;
            name.FontSize = two ? SmallName : NameSize;
            name.LineHeight = two ? SmallNameLine : NameLine;
            name.TextWrapping = two ? TextWrapping.Wrap : TextWrapping.NoWrap;
            name.MaxHeight = two ? 2 * SmallNameLine : double.PositiveInfinity;
        }
        return base.MeasureOverride(constraint);
    }
}
