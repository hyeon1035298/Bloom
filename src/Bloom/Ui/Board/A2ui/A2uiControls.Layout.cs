using System;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.A2ui;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The layout parts: Row, Column, List, Card, Tabs, Modal and Divider. The card has no scroll of its own (its height
/// follows what it holds), so a Column's justify and a weight inside it have nothing to share and are not used; a Row
/// shares its width by weight, and lets its words wrap when nothing is weighted. A Modal opens in place under its
/// trigger, never as a popup over the zoomed board.
internal sealed partial class A2uiControls
{
    private FrameworkElement Column(A2uiNode node)
    {
        var panel = new StackPanel();
        string? align = Str(node, "align");
        for (int i = 0; i < node.Children.Count; i++)
        {
            var part = Build(node.Children[i]);
            if (i > 0) Below(part, ColumnGap);
            AlignAcross(part, align);
            panel.Children.Add(part);
        }
        return panel;
    }

    private FrameworkElement Row(A2uiNode node)
    {
        var grid = new Grid();
        string justify = Str(node, "justify") ?? "start";
        var across = Str(node, "align") switch
        {
            "start" => VerticalAlignment.Top,
            "end" => VerticalAlignment.Bottom,
            "stretch" => VerticalAlignment.Stretch,
            _ => VerticalAlignment.Center,
        };
        bool weighted = node.Children.Any(c => Weight(c) > 0);
        bool spread = !weighted && justify is "spaceBetween" or "spaceAround" or "spaceEvenly";
        bool before = !weighted && justify is "end" or "center" or "spaceAround" or "spaceEvenly";
        bool after = !weighted && justify is "center" or "spaceAround" or "spaceEvenly";
        if (before) Spacer(grid);
        for (int i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            if (i > 0 && spread) Spacer(grid);
            double weight = Weight(child);
            // nothing weighted: words take what is left so they wrap inside the card instead of running past it
            bool share = weight > 0 || (!weighted && (justify == "stretch" || (justify == "start" && child.Type == "Text")));
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = share ? new GridLength(weight > 0 ? weight : 1, GridUnitType.Star) : GridLength.Auto });
            var part = Build(child);
            if (i > 0) part.Margin = new Thickness(part.Margin.Left + RowGap, part.Margin.Top, part.Margin.Right, part.Margin.Bottom);
            part.VerticalAlignment = across;
            Grid.SetColumn(part, grid.ColumnDefinitions.Count - 1);
            grid.Children.Add(part);
        }
        if (after) Spacer(grid);
        return grid;
    }

    private static void Spacer(Grid grid) => grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

    private FrameworkElement List(A2uiNode node)
    {
        string? align = Str(node, "align");
        if (Str(node, "direction") == "horizontal")
        {
            var wrap = new WrapPanel();
            foreach (var child in node.Children)
            {
                var part = Build(child);
                part.Margin = new Thickness(part.Margin.Left, part.Margin.Top, part.Margin.Right + RowGap, part.Margin.Bottom + RowGap);
                wrap.Children.Add(part);
            }
            return wrap;
        }
        var panel = new StackPanel();
        for (int i = 0; i < node.Children.Count; i++)
        {
            var child = node.Children[i];
            var part = Build(child);
            if (i > 0) Below(part, child.Type == "CheckBox" ? CheckListGap : ListGap);
            AlignAcross(part, align);
            panel.Children.Add(part);
        }
        return panel;
    }

    private FrameworkElement Card(A2uiNode node)
    {
        var card = new SmoothBorder
        {
            Role = () => Radii.Card(8),
            Background = Theme.P.Card,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(10, 9, 10, 10),
        };
        if (node.Slots.TryGetValue("child", out var child)) card.Child = Build(child);
        return card;
    }

    private FrameworkElement Tabs(A2uiNode node)
    {
        var titles = (Array(node, "tabs") ?? []).Select((tab, i) => (i.ToString(CultureInfo.InvariantCulture), A2uiJson.ToText((tab as JsonObject)?["title"]))).ToList();
        var panel = new StackPanel();
        if (titles.Count == 0) return panel;
        int picked = Math.Clamp(view.TabOf(node.Id), 0, titles.Count - 1);
        var choice = KeepPress(new Segmented(titles, picked.ToString(CultureInfo.InvariantCulture)) { HorizontalAlignment = HorizontalAlignment.Left });
        string id = node.Id;
        choice.Picked += value => view.SelectTab(id, int.Parse(value, CultureInfo.InvariantCulture));
        panel.Children.Add(choice);
        if (node.Slots.TryGetValue($"tabs/{picked.ToString(CultureInfo.InvariantCulture)}/child", out var shown))
        {
            var part = Build(shown);
            Below(part, 10);
            panel.Children.Add(part);
        }
        return panel;
    }

    /// The trigger with a disclosure mark before it; the content under it while open. A Button as the trigger opens
    /// and closes it too (and still runs its own action).
    private FrameworkElement Modal(A2uiNode node)
    {
        string id = node.Id;
        bool open = view.IsOpen(id);
        var mark = Theme.Glyph(G.ChevronDown, 11, Theme.P.TextDim);
        if (!open) mark.RenderTransform = new RotateTransform(-90, 5.5, 5.5);
        var toggle = Pressable(new SmoothBorder
        {
            Width = 24,
            Height = 24,
            CornerRadius = Radii.Control(6, 24),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = mark,
            Margin = new Thickness(-4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = open ? Tr("접기", "Collapse") : Tr("펼치기", "Expand"),
        }, () => view.Toggle(id));
        toggle.MouseEnter += (_, _) => toggle.Background = Theme.P.Hover;
        toggle.MouseLeave += (_, _) => toggle.Background = Brushes.Transparent;

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.Children.Add(toggle);
        if (node.Slots.TryGetValue("trigger", out var trigger))
        {
            if (trigger.Type == "Button") modalTriggers[trigger.Id] = id;
            var face = Build(trigger);
            face.HorizontalAlignment = HorizontalAlignment.Left;
            Grid.SetColumn(face, 1);
            head.Children.Add(face);
        }
        var panel = new StackPanel();
        panel.Children.Add(head);
        if (open && node.Slots.TryGetValue("content", out var content))
        {
            var inside = new SmoothBorder
            {
                Role = () => Radii.Card(8),
                Background = Theme.P.Card,
                BorderBrush = Theme.P.CardLine,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(10, 9, 10, 10),
                Margin = new Thickness(0, 8, 0, 0),
                Child = Build(content),
            };
            panel.Children.Add(inside);
        }
        return panel;
    }

    private static FrameworkElement Divider(A2uiNode node) => Str(node, "axis") == "vertical"
        ? new Border { Width = 1, MinHeight = 16, Background = Theme.P.Line, VerticalAlignment = VerticalAlignment.Stretch }
        : new Border { Height = 1, Background = Theme.P.Line, Margin = new Thickness(0, 2, 0, 2) };

    /// `part` set `gap` below what is above it, its own margin kept.
    private static void Below(FrameworkElement part, double gap) =>
        part.Margin = new Thickness(part.Margin.Left, part.Margin.Top + gap, part.Margin.Right, part.Margin.Bottom);

    /// A Column's or a List's align for its parts; without one each part keeps its own.
    private static void AlignAcross(FrameworkElement part, string? align)
    {
        switch (align)
        {
            case "start":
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
