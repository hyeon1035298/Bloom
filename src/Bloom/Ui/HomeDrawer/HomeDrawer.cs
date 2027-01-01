using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// The drawer rests over the foot of the page. Only its tiles scroll; the page keeps its height. Upright it is a page of
/// 홈 편집's panel (HomePanel): its tabs in as many lines as they take, the tiles down the rest, the help under them.
internal sealed class HomeDrawer : SmoothBorder
{
    /// From its edges to the tabs, the tiles' cards and the words; over and under the tabs, and under the tiles' names.
    private const double Side = 14, HeadAbove = 12, HeadBelow = 12 - DrawerRow.Above, Below = 10;

    private const double Button = 30, Chevron = 11, LineText = 14, HelpText = 13;

    private readonly Segmented tabs;
    private readonly TextBlock help, words;
    private readonly Grid open;
    private readonly Action<string> picked;
    private bool folded;

    /// `options`: the tabs, `tab` the chosen one; `picked`: another is. `fold`: it is to be folded (true) or opened, by its
    /// own button.
    public HomeDrawer(IEnumerable<(string value, string label)> options, string tab, Action<string> picked, Action<bool> fold, bool upright = false)
    {
        this.picked = picked;
        Row = new DrawerRow(Side, upright);
        words = Theme.T("", LineText, Theme.P.TextOnFrame, ellipsis: !upright);
        words.HorizontalAlignment = HorizontalAlignment.Center;
        words.IsHitTestVisible = false;
        if (upright)
        {
            tabs = new Segmented(options, tab, form: SegmentedForm.Chips) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Side, 0, Side - 6, 12 - 6 - DrawerRow.Above) };
            help = Theme.T("", HelpText, Theme.P.TextOnFrame, ellipsis: false);
            help.Margin = new Thickness(Side + 2, 8, Side, Side);
            help.TextWrapping = words.TextWrapping = TextWrapping.Wrap;
            words.Margin = new Thickness(Side, 24, Side, 0);
            words.TextAlignment = TextAlignment.Center;
            words.VerticalAlignment = VerticalAlignment.Top;
            open = Stack(tabs, new GridLength(1, GridUnitType.Star), help);
            tabs.TakeKeyboard();
            tabs.Picked += picked;
            Child = open;
            return;
        }
        CornerRadius = Radii.Menu;
        (Background, BorderBrush, BorderThickness) = (Theme.P.Drawer, Theme.P.Line, new Thickness(1));
        Margin = new Thickness(8, 0, 8, 8);

        tabs = new Segmented(options, tab, form: SegmentedForm.Tabs) { HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, Button + Side, 0) };
        tabs.TakeKeyboard();
        tabs.Picked += picked;
        help = Theme.T("", HelpText, Theme.P.TextFaint, ellipsis: false);
        help.Margin = new Thickness(0, 0, 8, 1);
        HeadEnd.SetGives(help, 1);
        var end = new HeadEnd(tabs) { HorizontalAlignment = HorizontalAlignment.Right, Children = { help, Fold(G.Down, Tr("접기", "Collapse"), () => fold(true)) } };
        var head = new Grid { Margin = new Thickness(Side, HeadAbove, Side, HeadBelow), Children = { tabs, end } };

        open = Stack(head, GridLength.Auto);
        open.Margin = new Thickness(0, 0, 0, Below);
        Child = open;
    }

    /// `head` over the tiles, or the words in their place, `foot` under them.
    private Grid Stack(FrameworkElement head, GridLength room, FrameworkElement? foot = null)
    {
        var all = new Grid();
        foreach (var high in new[] { GridLength.Auto, room, GridLength.Auto }) all.RowDefinitions.Add(new RowDefinition { Height = high });
        Grid.SetRow(Row, 1);
        Grid.SetRow(words, 1);
        foreach (var part in new[] { head, Row, words }) all.Children.Add(part);
        if (foot is null) return all;
        Grid.SetRow(foot, 2);
        all.Children.Add(foot);
        return all;
    }

    public static string Title => Tr("블록 넣기", "Add blocks");

    public DrawerRow Row { get; }

    public bool Folded
    {
        get => folded;
        set
        {
            folded = value;
            open.Visibility = value ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    /// The tab shown as the chosen one, when it was not picked here.
    public void ShowTab(string tab) => tabs.Set(tab);

    /// The line of help beside the tabs.
    public string Help
    {
        set => help.Text = value;
    }

    /// Said in the middle of the row where a tab has nothing to put in.
    public string? Words
    {
        set
        {
            words.Text = value ?? "";
            // the tab is as high as the others
            Row.MinHeight = value is null || Row.Tiles.Count > 0 ? 0 : DrawerTile.Whole;
        }
    }

    /// The keyboard comes to it: to the first tile in sight, or the tabs where there is none.
    public void TakeFocus()
    {
        UpdateLayout(); // just opened, the tiles have no place yet
        if (!folded && !Row.Focus(Row.FirstInSight)) tabs.FocusChosen();
    }

    /// An arrow, Home or End on what has the keyboard here: ← → along the tabs or the tiles, ↑ ↓ from one to the other.
    public bool Walk(Key key)
    {
        if (key is not (Key.Left or Key.Right or Key.Up or Key.Down or Key.Home or Key.End)) return false;
        if (tabs.IsKeyboardFocusWithin)
        {
            if (key is Key.Left or Key.Right)
            {
                string was = tabs.Value, now = tabs.Step(key == Key.Left ? -1 : 1);
                if (now != was) picked(now);
            }
            else if (key == Key.Down) Row.Focus(Row.FirstInSight);
        }
        else if (!Row.Walk(key)) tabs.FocusChosen();
        return true;
    }

    private static InvokeBorder Fold(char sign, string what, Action act)
    {
        var glyph = Theme.Glyph(sign, Chevron, Theme.P.TextDim);
        var b = new InvokeBorder(act) { Child = glyph, Width = Button, Height = Button, CornerRadius = Radii.Control(Button), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = what };
        Press(b, act);
        return b;
    }

    private static void Press(InvokeBorder b, Action act)
    {
        b.TakeKeyboard();
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            act();
        };
    }
}
