using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// The live samples beside their names in a settings row. Hovering shows the same picture at reading size.
internal sealed class StyleTiles : Grid
{
    private const double Gap = 4, PreviewWidth = 42, PreviewHeight = 27;
    private sealed record Tile(string Value, SmoothBorder Plane, TextBlock Name);

    private readonly List<Tile> tiles = new();
    private bool lit;

    public string Value { get; private set; }
    public event Action<string>? Picked;

    public StyleTiles(IEnumerable<(string value, string label)> options, string value)
    {
        Value = value;
        VerticalAlignment = VerticalAlignment.Center;
        foreach (var (v, label) in options)
        {
            var tile = Make(v, label);
            if (tiles.Count > 0) ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
            SetColumn(tile.Plane, ColumnDefinitions.Count);
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            tiles.Add(tile);
            Children.Add(tile.Plane);
        }
        Paint();
    }

    private Tile Make(string value, string label)
    {
        var name = Theme.Label(label, 13, Theme.P.TextDim, inBorder: true);
        name.Margin = new Thickness(8, 0, 6, 0);
        var sample = new StylePicture(value) { Width = PreviewWidth, Height = PreviewHeight, VerticalAlignment = VerticalAlignment.Center };
        void Pick()
        {
            Set(value);
            Picked?.Invoke(value);
        }
        var plane = new InvokeBorder(Pick)
        {
            CornerRadius = Radii.Field,
            BorderThickness = new Thickness(1),
            Padding = new Thickness(4),
            Cursor = Cursors.Hand,
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { sample, name } },
            ToolTip = new StylePicture(value) { Width = 320 },
        };
        AutomationProperties.SetName(plane, label);
        plane.TakePointer();
        plane.MouseEnter += (_, _) => Paint();
        plane.MouseLeave += (_, _) => Paint();
        return new Tile(value, plane, name);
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
        foreach (var (value, plane, name) in tiles)
        {
            bool on = value == Value;
            plane.Background = on ? p.SegOn : plane.IsMouseOver ? p.Hover : p.Tile;
            plane.BorderBrush = on && (lit || p.ContrastTheme) ? p.Mark : on ? p.EdgeStrong : p.Line;
            name.Foreground = on ? p.Text : p.TextDim;
            AutomationProperties.SetItemStatus(plane, on ? Tr("선택됨", "Selected") : "");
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
