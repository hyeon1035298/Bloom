using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using Bloom.Search;

namespace Bloom.Ui;

/// 스타일's choice: a tile for each style, a picture of the launcher in it (StylePicture) over its name and a circle, checked
/// on the one in use. The tiles share the width from its start, each TileWide at the most. Click or ←→ picks, Enter goes
/// round; while the page's keyboard is on the choice (Lit) the picked tile comes up a step.
internal sealed class StyleTiles : Grid
{
    private const double TileWide = 360, Gap = 12, TilePad = 8, CaptionHeight = 46, NameSize = 14, CircleSize = 22;

    private static CornerRadius TileCorner => Radii.Row;

    private sealed record Tile(string Value, SmoothBorder Plane, TextBlock Name, SmoothBorder Circle, UIElement Ring, UIElement Check);

    private readonly List<Tile> tiles = new();
    private bool lit;

    public string Value { get; private set; }
    public event Action<string>? Picked;

    public StyleTiles(IEnumerable<(string value, string label)> options, string value)
    {
        Value = value;
        foreach (var (v, label) in options)
        {
            var tile = Make(v, label);
            if (tiles.Count > 0) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
            SetColumn(tile.Plane, ColumnDefinitions.Count);
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star), MaxWidth = TileWide });
            tiles.Add(tile);
            Children.Add(tile.Plane);
        }
        Paint();
    }

    private Tile Make(string value, string label)
    {
        var name = Theme.T(label, NameSize, Theme.P.TextDim, Theme.Semi);
        name.Margin = new Thickness(8, 0, 0, 0);
        var ring = new Ellipse { StrokeThickness = 1.5, Stroke = Theme.P.EdgeStrong };
        var check = Theme.Glyph(G.Check, 12, Theme.P.AccentInk);
        check.HorizontalAlignment = HorizontalAlignment.Center;
        check.VerticalAlignment = VerticalAlignment.Center;
        var circle = new SmoothBorder
        {
            Width = CircleSize,
            Height = CircleSize,
            CornerRadius = new CornerRadius(CircleSize / 2),
            Margin = new Thickness(8, 0, 6, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new Grid { Children = { ring, check } },
        };
        var caption = new DockPanel { Height = CaptionHeight };
        DockPanel.SetDock(circle, Dock.Right);
        caption.Children.Add(circle);
        caption.Children.Add(name);
        void Pick()
        {
            Set(value);
            Picked?.Invoke(value);
        }
        var plane = new InvokeBorder(Pick)
        {
            CornerRadius = TileCorner,
            Padding = new Thickness(TilePad, TilePad, TilePad, 0),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Top,
            Child = new StackPanel { Children = { new StylePicture(value), caption } },
        };
        AutomationProperties.SetName(plane, label);
        plane.MouseLeftButtonUp += (_, e) =>
        {
            Pick();
            e.Handled = true;
        };
        plane.MouseEnter += (_, _) => Paint();
        plane.MouseLeave += (_, _) => Paint();
        return new Tile(value, plane, name, circle, ring, check);
    }

    /// Whether the page's keyboard is on the choice.
    public bool Lit
    {
        set
        {
            lit = value;
            Paint();
        }
    }

    private void Set(string v)
    {
        Value = v;
        Paint();
    }

    private void Paint()
    {
        var p = Theme.P;
        foreach (var (value, plane, name, circle, ring, check) in tiles)
        {
            bool on = value == Value;
            plane.Background = on ? lit ? p.SegOn : p.Selected : plane.IsMouseOver ? p.Hover : p.Card;
            name.Foreground = on ? p.Text : p.TextDim;
            AutomationProperties.SetItemStatus(plane, on ? Tr("선택됨", "Selected") : "");
            circle.Background = on ? p.Accent : null;
            ring.Visibility = on ? Visibility.Collapsed : Visibility.Visible;
            check.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// The choice moved by `delta` (←→ on it) and the value it lands on.
    public string Step(int delta)
    {
        Set(tiles[Math.Clamp(tiles.FindIndex(t => t.Value == Value) + delta, 0, tiles.Count - 1)].Value);
        return Value;
    }

    /// The next style, back to the first after the last (Enter on it).
    public string Cycle()
    {
        Set(tiles[(tiles.FindIndex(t => t.Value == Value) + 1) % tiles.Count].Value);
        return Value;
    }
}
