using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.OpenUi;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The layout parts: Stack, Card, Tabs, Accordion and Separator. The card has no scroll of its own (its height follows
/// what it holds), so a column's justify has nothing to share and is not used; a row shares its width among the parts
/// that are not buttons or chips, so words wrap inside the card instead of running past it. An accordion section opens
/// in place under its title, never as a popup over the zoomed board.
internal sealed partial class LiveCardControls
{
    /// Space between a column's parts and between a row's when the program names no gap.
    private const double ColumnGap = 9, RowGap = 8;

    /// The gap names a Stack takes, in board units.
    private static readonly Dictionary<string, double> Gaps = new(System.StringComparer.Ordinal)
    {
        ["none"] = 0,
        ["xs"] = 4,
        ["s"] = 6,
        ["m"] = 9,
        ["l"] = 14,
        ["xl"] = 20,
        ["2xl"] = 28,
    };

    /// Types that keep their own width in a row (the rest share what is left).
    private static readonly HashSet<string> OwnWidth = new(System.StringComparer.Ordinal) { "Button", "Buttons", "ColorSwatch", "Separator" };

    private FrameworkElement Stack(OpenUiNode node)
    {
        var parts = Nodes(node, "children");
        bool row = Str(node, "direction") == "row";
        double gap = Str(node, "gap") is { } named && Gaps.TryGetValue(named, out double g) ? g : row ? RowGap : ColumnGap;
        if (!row) return Column(parts, gap, Str(node, "align"));
        if (Bool(node, "wrap"))
        {
            var wrap = new WrapPanel { Margin = new Thickness(0, 0, -gap, -gap) };
            foreach (var child in parts)
            {
                var part = Part(child);
                part.Margin = new Thickness(part.Margin.Left, part.Margin.Top, part.Margin.Right + gap, part.Margin.Bottom + gap);
                wrap.Children.Add(part);
            }
            return wrap;
        }
        return Row(parts, gap, Str(node, "align"), Str(node, "justify") ?? "start");
    }

    /// Parts one under another, `gap` apart, each aligned across as `align` says (or as it aligns itself).
    private StackPanel Column(IReadOnlyList<OpenUiNode> parts, double gap, string? align)
    {
        var panel = new StackPanel();
        for (int i = 0; i < parts.Count; i++)
        {
            var part = Part(parts[i]);
            if (i > 0) Below(part, gap);
            AlignAcross(part, align);
            panel.Children.Add(part);
        }
        return panel;
    }

    private Grid Row(IReadOnlyList<OpenUiNode> parts, double gap, string? align, string justify)
    {
        var grid = new Grid();
        var across = align switch
        {
            "start" => VerticalAlignment.Top,
            "end" => VerticalAlignment.Bottom,
            "stretch" => VerticalAlignment.Stretch,
            _ => VerticalAlignment.Center,
        };
        bool spread = justify is "between" or "around" or "evenly";
        bool before = justify is "end" or "center" or "around" or "evenly";
        bool after = justify is "center" or "around" or "evenly";
        if (before) Spacer(grid);
        for (int i = 0; i < parts.Count; i++)
        {
            var child = parts[i];
            if (i > 0 && spread) Spacer(grid);
            bool share = justify == "start" && !OwnWidth.Contains(child.Type);
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = share ? new GridLength(1, GridUnitType.Star) : GridLength.Auto });
            var part = Part(child);
            if (i > 0) part.Margin = new Thickness(part.Margin.Left + gap, part.Margin.Top, part.Margin.Right, part.Margin.Bottom);
            part.VerticalAlignment = across;
            Grid.SetColumn(part, grid.ColumnDefinitions.Count - 1);
            grid.Children.Add(part);
        }
        if (after) Spacer(grid);
        return grid;
    }

    private static void Spacer(Grid grid) => grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

    /// A framed group: a card (raised, with a line), sunk (in the well's shade) or clear (no frame at all).
    private FrameworkElement Card(OpenUiNode node)
    {
        var inside = Column(Nodes(node, "children"), ColumnGap, null);
        return Str(node, "variant") switch
        {
            "clear" => inside,
            "sunk" => new SmoothBorder { Role = () => Radii.Card(8), Background = Theme.P.Well, Padding = new Thickness(10, 9, 10, 10), Child = inside },
            _ => new SmoothBorder
            {
                Role = () => Radii.Card(8),
                Background = Theme.P.Card,
                BorderBrush = Theme.P.CardLine,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 9, 10, 10),
                Child = inside,
            },
        };
    }

    /// The tab titles as one segmented control, the picked tab's content under it. The pick lives in the view (it is
    /// not stored): a card opened again shows its first tab.
    private FrameworkElement Tabs(OpenUiNode node)
    {
        var items = Nodes(node, "items").Where(i => i.Type == "TabItem").ToList();
        var panel = new StackPanel();
        if (items.Count == 0) return panel;
        var titles = items.Select((item, i) => (ValueOf(item, i), Words(item, "trigger"))).ToList();
        string key = KeyOf(node);
        string picked = view.TabOf(key) is { } chosen && titles.Exists(t => t.Item1 == chosen) ? chosen : titles[0].Item1;
        var choice = KeepPress(new Segmented(titles, picked) { HorizontalAlignment = HorizontalAlignment.Left });
        choice.Picked += value => view.SelectTab(key, value);
        panel.Children.Add(choice);
        int shown = titles.FindIndex(t => t.Item1 == picked);
        var content = Column(Nodes(items[shown], "content"), ColumnGap, null);
        Below(content, 10);
        panel.Children.Add(content);
        return panel;
    }

    /// An item's value, or its place when it has none (two items without one still differ).
    private static string ValueOf(OpenUiNode item, int index) => Words(item, "value") is { Length: > 0 } value ? value : "#" + index.ToString(System.Globalization.CultureInfo.InvariantCulture);

    /// One row per section, its title after a disclosure mark; the content under it while open. The whole row opens
    /// and closes it, and is a button to UI Automation.
    private FrameworkElement Accordion(OpenUiNode node)
    {
        var panel = new StackPanel();
        string key = KeyOf(node);
        var items = Nodes(node, "items").Where(i => i.Type == "AccordionItem").ToList();
        for (int i = 0; i < items.Count; i++)
        {
            var item = items[i];
            string section = key + "/" + ValueOf(item, i);
            bool open = view.IsOpen(section);
            var mark = Theme.Glyph(G.ChevronDown, 11, Theme.P.TextDim);
            mark.Margin = new Thickness(0, 0, 8, 0);
            mark.VerticalAlignment = VerticalAlignment.Center;
            if (!open) mark.RenderTransform = new RotateTransform(-90, 5.5, 5.5);
            string title = Words(item, "trigger");
            var words = Theme.T(Bloom.Core.Hangul.KeepAll(title), BodySize, Theme.P.Text, Theme.Medium, false);
            words.TextWrapping = TextWrapping.Wrap;
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(mark);
            line.Children.Add(words);
            var head = Pressable(new InvokeBorder(() => view.Toggle(section))
            {
                Child = line,
                Padding = new Thickness(6, 4, 6, 4),
                Margin = new Thickness(-6, i > 0 ? 4 : 0, -6, 0),
                CornerRadius = Radii.Row(6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                ToolTip = open ? Tr("접기", "Collapse") : Tr("펼치기", "Expand"),
            }, () => view.Toggle(section));
            AutomationProperties.SetName(head, title);
            head.MouseEnter += (_, _) => head.Background = Theme.P.Hover;
            head.MouseLeave += (_, _) => head.Background = Brushes.Transparent;
            panel.Children.Add(head);
            if (!open) continue;
            panel.Children.Add(new SmoothBorder
            {
                Role = () => Radii.Card(8),
                Background = Theme.P.Card,
                BorderBrush = Theme.P.CardLine,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 9, 10, 10),
                Margin = new Thickness(0, 6, 0, 2),
                Child = Column(Nodes(item, "content"), ColumnGap, null),
            });
        }
        return panel;
    }

    private static FrameworkElement Separator(OpenUiNode node) => Str(node, "orientation") == "vertical"
        ? new Border { Width = 1, MinHeight = 16, Background = Theme.P.Line, VerticalAlignment = VerticalAlignment.Stretch }
        : new Border { Height = 1, Background = Theme.P.Line, Margin = new Thickness(0, 2, 0, 2) };

    /// `part` set `gap` below what is above it, its own margin kept.
    private static void Below(FrameworkElement part, double gap) =>
        part.Margin = new Thickness(part.Margin.Left, part.Margin.Top + gap, part.Margin.Right, part.Margin.Bottom);

    /// A column's align for its parts; without one each part keeps its own.
    private static void AlignAcross(FrameworkElement part, string? align)
    {
        switch (align)
        {
            case "start":
            case "baseline":
                part.HorizontalAlignment = HorizontalAlignment.Left;
                break;
            case "center":
                part.HorizontalAlignment = HorizontalAlignment.Center;
                break;
            case "end":
                part.HorizontalAlignment = HorizontalAlignment.Right;
                break;
            case "stretch":
                part.HorizontalAlignment = HorizontalAlignment.Stretch;
                break;
        }
    }
}
