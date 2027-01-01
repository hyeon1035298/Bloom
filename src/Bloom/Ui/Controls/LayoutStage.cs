using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The window layout's picture over its places: the window to move and the place chosen in words at the left, with the
/// steps there are, and the PC's monitors with that window at that place at the right.
internal sealed class LayoutStage : SmoothBorder
{
    /// The least width of the words, which a place's name stays within, and between them and the monitors.
    private const double WordsWide = 328, WordsGap = 14;

    private const double AppIcon = 32, AppGap = 12, ButtonGap = 8;

    /// The name's sizes, the largest that holds it in one line, and its line as a part of the size.
    private static readonly double[] NameSizes = [56, 44, 36, 28];

    private const double NameLine = 64 / 56.0;

    /// From the shortcut's line to the buttons.
    private const double ButtonsAbove = 26;

    private static readonly Thickness Room = new(32, 28, 28, 24);

    /// A stage lower than this is drawn closer together, with a small name, so that the window's name keeps its place
    /// over it.
    private const double LowStage = 260, LowName = 28, LowButtonsAbove = 14;

    private static readonly Thickness LowRoom = new(32, 18, 28, 18);

    private bool Low => Height < LowStage;

    private readonly StackPanel head = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel foot = new() { VerticalAlignment = VerticalAlignment.Bottom };
    private readonly MonitorPicture monitors = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(WordsGap, 0, 0, 0) };
    private LayoutScene? scene;

    public LayoutStage()
    {
        Role = () => Radii.Pane;
        Background = Theme.P.Selected;
        Margin = new Thickness(LauncherSpace.Side, 0, LauncherSpace.Side, 0);
        var words = new Grid { MinWidth = WordsWide };
        words.Children.Add(head);
        words.Children.Add(foot);
        var both = new Grid();
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        both.Children.Add(words);
        Grid.SetColumn(monitors, 1);
        both.Children.Add(monitors);
        Child = both;
    }

    /// `place`: the one chosen (null: none is, the window shows where it is); `shortcut`: the keys it has; `steps`: the
    /// buttons under it, the main one first.
    public void Show(LayoutScene now, Layout? place, string? shortcut, params UIElement?[] steps)
    {
        if (!ReferenceEquals(scene, now)) ShowWindow(now);
        scene = now;
        Padding = Low ? LowRoom : Room;
        foot.Children.Clear();
        if (place is not null)
        {
            foot.Children.Add(PlaceName(place.Name));
            var keys = Theme.T(shortcut is null ? Tr("단축키 없음", "No shortcut key") : Hotkeys.Label(shortcut), 15, Theme.P.TextDim);
            keys.Margin = new Thickness(1, 4, 0, 0);
            foot.Children.Add(keys);
        }
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, Low ? LowButtonsAbove : ButtonsAbove, 0, 0) };
        foreach (var step in steps)
        {
            if (step is not FrameworkElement b) continue;
            if (buttons.Children.Count > 0) b.Margin = new Thickness(ButtonGap, 0, 0, 0);
            buttons.Children.Add(b);
        }
        if (buttons.Children.Count > 0) foot.Children.Add(buttons);
        monitors.Show(now, place);
    }

    /// Lets go of what it shows, while another view is on.
    public void Clear()
    {
        scene = null;
        head.Children.Clear();
        foot.Children.Clear();
    }

    private void ShowWindow(LayoutScene now)
    {
        head.Children.Clear();
        if (now is not { App: { } app, Icon: { } spec }) return;
        head.Children.Add(Icons.Build(spec, AppIcon));
        var name = Theme.T(Hangul.KeepAll(app), 16, Theme.P.Text, Theme.Semi);
        name.Margin = new Thickness(AppGap, 0, 0, 0);
        name.MaxWidth = WordsWide - AppIcon - AppGap;
        head.Children.Add(name);
        head.ToolTip = now.Title ?? app;
    }

    private TextBlock PlaceName(string text)
    {
        double most = Low ? LowName : NameSizes[0], size = Array.Find(NameSizes, s => s <= most && TextWidth.Of(text, s, Theme.Regular) <= WordsWide);
        if (size <= 0) size = NameSizes[^1];
        var name = Theme.T(text, size, Theme.P.Text);
        name.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        name.LineHeight = Math.Round(size * NameLine);
        name.MaxWidth = WordsWide;
        name.HorizontalAlignment = HorizontalAlignment.Left;
        return name;
    }
}
