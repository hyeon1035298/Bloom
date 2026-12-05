using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// 이슬's sidebar (the approved frame's `.nav`): the list runs edge to edge on the window's ground, 10 px in from its
/// sides; each category a 30 px line with its glyph on a coloured tile (NavTiles); the open one filled with the
/// accent's selection shade under off-white words; small semibold section titles. Same keys and clicks as the default
/// list (BuildNav, SubNav).
internal sealed partial class SettingsView
{
    /// 이슬: how far the lines sit in from the sidebar's edges, and their words from the line's.
    private const double DewNavInset = 10, DewNavPad = 8;

    /// 이슬: the gap between a tile and its name; a sub-page's name lines up with its parent's.
    private const double DewTileGap = 9, DewSubIndent = DewNavPad + NavTiles.Size + DewTileGap;

    /// A section's title, or a hairline before the categories that have none (데이터, 정보).
    private static FrameworkElement DewSection(string section, bool first)
    {
        var tones = DewTones.Now;
        if (section.Length == 0)
            return new SmoothBorder { Height = 1, Background = Theme.P.Line, Margin = new Thickness(DewNavInset + DewNavPad, 8, DewNavInset + DewNavPad, 8) };
        var head = Theme.T(section, 11, tones.Faint, Theme.Semi, false);
        head.Margin = new Thickness(DewNavInset + DewNavPad, first ? 2 : 10, 12, 4);
        return head;
    }

    /// A category: its tile and name, and how many lines match while filtering (`count` 0: none shown).
    private FrameworkElement DewNav(string key, string title, char glyph, bool on, int count, bool dim)
    {
        var tones = DewTones.Now;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var tile = new SmoothBorder
        {
            Width = NavTiles.Size,
            Height = NavTiles.Size,
            CornerRadius = new CornerRadius(NavTiles.Radius),
            Background = NavTiles.Fill(key),
            TopLine = tones.TileTop,
            Margin = new Thickness(0, 0, DewTileGap, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Glyph(glyph, NavTiles.GlyphSize, Palette.OffWhiteBrush),
        };
        g.Children.Add(tile);
        var t = Theme.Label(title, 13, on ? Palette.OffWhiteBrush : Theme.P.Text, Theme.Regular, true);
        Grid.SetColumn(t, 1);
        g.Children.Add(t);
        if (count > 0)
        {
            var c = Theme.Label(count.ToString(), 11, on ? Palette.OffWhiteBrush : tones.Count, Theme.Regular);
            Grid.SetColumn(c, 2);
            g.Children.Add(c);
        }
        var item = DewLine(key, on, 30, new Thickness(DewNavPad, 0, DewNavPad, 0), g);
        item.Opacity = dim ? 0.45 : 1;
        return item;
    }

    /// A sub-page (an add-on under 애드온): no tile, its name under its parent's, its dot (running) or count at the end.
    private FrameworkElement DewSubNav(string key, string title, Brush? mark, bool on, int count, bool filtering)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var t = Theme.Label(title, 12.5, on ? Palette.OffWhiteBrush : Theme.P.TextDim, Theme.Regular, true);
        g.Children.Add(t);
        FrameworkElement? end = filtering
            ? count > 0 ? Theme.Label(count.ToString(), 11, on ? Palette.OffWhiteBrush : DewTones.Now.Count, Theme.Regular) : null
            : mark is null ? null : new SmoothBorder { Width = 6, Height = 6, CornerRadius = new CornerRadius(3), Background = mark, VerticalAlignment = VerticalAlignment.Center };
        if (end is not null)
        {
            Grid.SetColumn(end, 1);
            g.Children.Add(end);
        }
        var item = DewLine(key, on, 28, new Thickness(DewSubIndent, 0, DewNavPad, 0), g);
        item.Opacity = filtering && count == 0 ? 0.45 : 1;
        return item;
    }

    /// A line of the list: the open one filled (the accent's selection shade, a light along its top and a shade along
    /// its bottom), another lit under the mouse; a click opens its category.
    private SmoothBorder DewLine(string key, bool on, double height, Thickness padding, FrameworkElement content)
    {
        var tones = DewTones.Now;
        var item = new SmoothBorder
        {
            Height = height,
            CornerRadius = Radii.Row(8),
            Margin = new Thickness(DewNavInset, 0, DewNavInset, 0),
            Padding = padding,
            Background = on ? DewTones.Selected() : Brushes.Transparent,
            TopLine = on ? tones.SelectedTop : null,
            BottomLine = on ? tones.SelectedBottom : null,
            Cursor = Cursors.Hand,
            Child = content,
        };
        if (!on)
        {
            item.MouseEnter += (_, _) => item.Background = Theme.P.Hover;
            item.MouseLeave += (_, _) => item.Background = Brushes.Transparent;
        }
        item.MouseLeftButtonUp += (_, e) =>
        {
            Go(key);
            e.Handled = true;
        };
        return item;
    }
}
