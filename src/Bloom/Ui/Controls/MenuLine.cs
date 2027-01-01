using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// What is drawn inside a menu. The list keeps its own navigation; the tick marks the value even
/// while the keyboard is on a different row.
internal static class MenuLine
{
    private const double Start = MenuCard.Inset + PickerSpace.RowPad;

    public static Row Make(StackPanel list, string title, string? sub = null, FrameworkElement? lead = null,
        FrameworkElement? tail = null, bool check = false, bool danger = false, string? note = null)
    {
        var p = Theme.P;
        double gap = list.Children.Count > 0 && list.Children[^1] is Row ? PickerSpace.RowGap : 0;
        var row = new Row(null, string.IsNullOrEmpty(sub) ? PickerSpace.Row : 50)
        {
            Role = () => Radii.Row,
            Margin = new Thickness(MenuCard.Inset, gap, MenuCard.Inset, 0),
            Padding = new Thickness(0, 0, PickerSpace.RowEnd, 0),
        };
        AutomationProperties.SetName(row, title);
        if ((sub ?? note) is { Length: > 0 } help) AutomationProperties.SetHelpText(row, help);
        if (check) AutomationProperties.SetItemStatus(row, Tr("선택됨", "Selected"));
        row.Cells.ColumnDefinitions[0].Width = new GridLength(PickerSpace.RowPad);
        if (lead is not null)
        {
            lead.VerticalAlignment = VerticalAlignment.Center;
            lead.Margin = new Thickness(0, 0, PickerSpace.CellGap, 0);
            row.Add(lead, GridLength.Auto);
        }
        var name = Theme.T(title, PickerSpace.Words, danger ? p.Danger : p.Text);
        if (danger)
        {
            // Never elide the consequence of a destructive action.
            row.MinHeight = row.Height;
            row.Height = double.NaN;
            name.Text = Core.Hangul.KeepAll(title);
            name.TextWrapping = TextWrapping.Wrap;
            name.TextTrimming = TextTrimming.None;
            name.Margin = new Thickness(0, MenuCard.Inset, 0, MenuCard.Inset);
        }
        FrameworkElement words = name;
        if (!string.IsNullOrEmpty(sub))
        {
            var second = PickerSpace.Note(sub);
            second.Margin = new Thickness(0, 2, 0, 0);
            words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name, second } };
        }
        row.Add(words, new GridLength(1, GridUnitType.Star));
        if (tail is not null) End(tail);
        else if (!string.IsNullOrEmpty(note)) End(PickerSpace.Note(note));
        if (check) End(PickerSpace.Tick());
        return row;

        void End(FrameworkElement part)
        {
            part.Margin = new Thickness(PickerSpace.CellGap, 0, 0, 0);
            part.VerticalAlignment = VerticalAlignment.Center;
            row.Add(part, GridLength.Auto);
        }
    }

    public static Row Action(StackPanel list, ActionItem item, bool icons, bool shortcuts = false)
    {
        var ink = item.Danger ? Theme.P.Danger : Theme.P.TextDim;
        FrameworkElement? lead = !icons ? null
            : item.Glyph == G.Sparkle ? Theme.Sparkle(14, ink) // drawn: the icon font has none
            : Theme.Glyph(item.Glyph == '\0' ? G.App : item.Glyph, 16, ink);
        if (lead is not null) lead.Width = 16;
        var keys = shortcuts ? item.Keys : null;
        var row = Make(list, item.Title, lead: lead, tail: keys is null ? null : Keys.Caps(keys),
            check: item.On, danger: item.Danger, note: item.Note);
        if (!string.IsNullOrEmpty(keys)) AutomationProperties.SetAcceleratorKey(row, keys);
        return row;
    }

    public static TextBlock Section(string text)
    {
        var head = PickerSpace.Note(text);
        head.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        head.LineHeight = 18;
        head.Margin = new Thickness(Start, 8, Start, 4);
        return head;
    }

    public static Border Rule() => new() { Height = 1, Background = Theme.P.Line, Margin = new Thickness(Start, 6, Start, 6) };

    /// The search and its line across the top of the card.
    public static StackPanel Search(string placeholder, out TextBox search)
    {
        var p = Theme.P;
        var glass = Theme.Glyph(G.Search, 14, p.TextFaint);
        glass.Width = 14;
        glass.HorizontalAlignment = HorizontalAlignment.Left;
        glass.Margin = new Thickness(Start, 0, 0, 0);
        var hint = Theme.T(placeholder, PickerSpace.Words, p.TextFaint);
        hint.IsHitTestVisible = false;
        var field = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = PickerSpace.Words,
            Foreground = p.Text,
            CaretBrush = p.Accent,
            SelectionBrush = p.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Template = Launcher.BareTextBox(),
        };
        hint.Margin = field.Margin = new Thickness(Start + 14 + PickerSpace.CellGap, 0, Start, 0);
        AutomationProperties.SetName(field, placeholder);
        field.TextChanged += (_, _) => hint.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        search = field;
        return new StackPanel
        {
            Margin = new Thickness(0, MenuCard.Inset, 0, 0),
            Children =
            {
                new Grid { Height = 40, Children = { glass, hint, field } },
                new Border { Height = 1, Background = p.Line, Margin = new Thickness(Start, 0, Start, 6) },
            },
        };
    }
}
