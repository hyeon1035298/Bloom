using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// The menu beside a block, where 홈 편집 has no panel of its own (Launcher.HomePanel.cs): what is in it is in
/// Launcher.HomeChoices.cs.
internal sealed partial class Launcher
{
    private HomeMenu? blockMenu;
    internal HomeMenu? BlockMenuForQa => blockMenu;

    private void CloseBlockMenu()
    {
        if (blockMenu is not { } menu) return;
        blockMenu = null;
        bool held = menu.IsKeyboardFocusWithin;
        body.Children.Remove(menu);
        if (editLayer is not null) editLayer.Tools.Visibility = Visibility.Visible;
        PreviewMouseDown -= OutsideMenu;
        SizeChanged -= MenuSizeChanged;
        if (held) FocusBox();
    }

    private void MenuSizeChanged(object sender, SizeChangedEventArgs e) => CloseBlockMenu();

    private void OutsideMenu(object sender, MouseButtonEventArgs e)
    {
        if (blockMenu is not { } menu || menu.IsMouseOver) return;
        CloseBlockMenu();
        e.Handled = true;
        swallowUp = true;
    }

    private bool MenuKey(Key key, bool shift, bool ctrl)
    {
        if (blockMenu is not { } menu) return false;
        switch (key)
        {
            case Key.Escape:
                CloseBlockMenu();
                return true;
            case Key.Up or Key.Down or Key.Right or Key.Left or Key.Tab:
                menu.Choices.Step(key is Key.Up or Key.Left || key == Key.Tab && shift ? -1 : 1);
                return true;
            case Key.Z or Key.Y when ctrl:
                CloseBlockMenu();
                return EditKey(key, true, shift);
            case Key.Enter or Key.Space:
                menu.Choices.Select();
                return true;
            default:
                return true;
        }
    }

    /// The choices of block `key`, with the keyboard in them (`keyed`) or not: beside it, or on 홈 편집's panel.
    private void ShowBlockMenu(string key, int focus = 0, bool keyed = true)
    {
        if (panel is not null)
        {
            ShowBlockPage(key, keyed ? focus : null);
            return;
        }
        CloseBlockMenu();
        UpdateLayout();
        if (!EditsHome || homeGrid.Sheet?.Active[key] is null || BlockOf(key) is not { } block || BoxOf(block) is not { } box) return;
        var menu = new HomeMenu(NameOf(block.Keys));
        BlockChoices(menu.Choices, block, (change, again) =>
        {
            int was = menu.Choices.Index;
            CloseBlockMenu();
            change();
            if (again) ShowBlockMenu(key, Math.Max(0, was));
        });
        PlaceMenu(menu, box, focus);
    }

    private void PlaceMenu(HomeMenu menu, FrameworkElement box, int focus)
    {
        const double edge = 8;
        double wide = Math.Max(1, body.ActualWidth - 2 * edge), high = Math.Max(1, body.ActualHeight - 2 * edge);
        menu.Width = Math.Min(wide, HomeMenu.Across);
        menu.MaxHeight = high;
        menu.Measure(new Size(wide, high));
        var start = box.TranslatePoint(new Point(), body);
        double x = start.X * 2 + box.ActualWidth < body.ActualWidth
            ? start.X + box.ActualWidth + HomeMenu.From : start.X - HomeMenu.From - menu.Width;
        menu.Margin = new Thickness(Math.Clamp(x, edge, edge + wide - menu.Width),
            Math.Clamp(start.Y, edge, edge + high - Math.Min(high, menu.DesiredSize.Height)), 0, 0);
        menu.HorizontalAlignment = HorizontalAlignment.Left;
        menu.VerticalAlignment = VerticalAlignment.Top;
        Grid.SetRowSpan(menu, 2);
        Panel.SetZIndex(menu, 50);
        blockMenu = menu;
        if (editLayer is not null) editLayer.Tools.Visibility = Visibility.Hidden;
        body.Children.Add(menu);
        PreviewMouseDown += OutsideMenu;
        SizeChanged += MenuSizeChanged;
        menu.UpdateLayout();
        menu.Choices.First(focus);
    }
}
