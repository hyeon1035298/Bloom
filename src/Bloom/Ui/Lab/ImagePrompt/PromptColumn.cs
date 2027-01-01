using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using Bloom.Lab;

namespace Bloom.Ui;

/// Image to Prompt's left column: the layers, back to front, each with its part of the reference, its name and its
/// colour, and under them the colours measured on the reference. Before the start only the colours.
internal sealed class PromptColumn(Func<string, bool> copy)
{
    private const double ColourMark = 14;

    private readonly StudioColumn column = new();
    private readonly Dictionary<string, StudioRow> rows = new();

    /// A layer's row was pressed.
    public event Action<string>? Picked;

    public FrameworkElement View => column;

    /// `small`: the reference about as large as the rows need it; null while it is read.
    public void Show(ImagePromptDoc? doc, IReadOnlyList<PaletteShare> palette, BitmapSource? small, string? chosen)
    {
        column.Clear();
        rows.Clear();
        if (doc is not null)
        {
            column.Group(Tr("레이어", "Layers"));
            foreach (var layer in doc.Layers) column.Add(Row(layer, small));
        }
        Choose(chosen);
        if (palette.Count == 0) return;
        column.Group(doc is null ? Tr("추출한 색", "Measured colors") : Tr("색", "Colors"));
        column.Add(StudioColour.Bar(palette.Select(c => (c.Hex, c.Share)).ToList()));
        foreach (var c in palette) column.Add(new StudioColourRow(c.Hex, null, StudioColour.Percent(c.Share), copy));
    }

    public void Choose(string? id)
    {
        foreach (var (key, row) in rows) row.On = key == id;
    }

    private StudioRow Row(PromptLayer layer, BitmapSource? small)
    {
        bool empty = layer.Prompt.Length == 0;
        Rect? part = empty || layer.Box is not { } b ? null : new Rect(b.X / LayerBox.Full, b.Y / LayerBox.Full, b.W / LayerBox.Full, b.H / LayerBox.Full);
        FrameworkElement? mark = empty ? StudioRow.Meta(Tr("없음", "None"), Theme.P.TextFaint)
            : layer.Hex() is { } hex ? StudioColour.Swatch(hex, ColourMark) : null;
        bool named = layer.Name.Length > 0;
        var row = new StudioRow(StudioCrop.Of(small, part), named ? layer.Name : layer.Id, mark, named ? layer.Id : null);
        if (empty && row.Child is Panel line)
            foreach (var word in line.Children.OfType<TextBlock>()) word.Foreground = Theme.P.TextFaint;
        row.ToolTip = empty ? Tr("비어 있음", "Empty") : layer.Prompt;
        row.Picked += () => Picked?.Invoke(layer.Id);
        rows[layer.Id] = row;
        return row;
    }
}
