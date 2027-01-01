using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media.Imaging;
using Bloom.Lab;

namespace Bloom.Ui;

/// Extract Taste's left column: the pieces with their pictures, the colours with their role and hex, and the fonts with
/// their weights.
internal sealed class TasteColumn(Func<string, bool> copy)
{
    private readonly StudioColumn column = new();
    private readonly Dictionary<string, StudioRow> pieces = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StudioColourRow> colours = new(StringComparer.Ordinal);
    private readonly Dictionary<string, StudioRow> fonts = new(StringComparer.Ordinal);

    /// A piece (its id), a colour (its hex) or a font (its family) was pressed.
    public event Action<TastePick>? Picked;

    public FrameworkElement View => column;

    /// `small`: the pieces' pictures by id, about as large as the rows need them; empty while they are read.
    public void Show(IReadOnlyList<TastePiece> list, TasteSummary summary, IReadOnlyDictionary<string, BitmapSource> small, TastePick? chosen)
    {
        column.Clear();
        pieces.Clear();
        colours.Clear();
        fonts.Clear();
        if (list.Count > 0) column.Group(Tr("조각", "Pieces"));
        foreach (var p in list)
        {
            var row = new StudioRow(StudioCrop.Of(small.GetValueOrDefault(p.Id), new Rect(0, 0, 1, 1)), TasteBoards.ShortName(p.Name)) { ToolTip = p.Name };
            row.Picked += () => Picked?.Invoke(new TastePick(TastePickKind.Piece, p.Id));
            column.Add(pieces[p.Id] = row);
        }
        if (summary.Colors.Count > 0) column.Group(Tr("색", "Colors"));
        foreach (var c in summary.Colors)
        {
            if (colours.ContainsKey(c.Hex)) continue;
            string hex = c.Hex.ToUpperInvariant();
            column.Add(colours[c.Hex] = new StudioColourRow(hex, c.Role.Length > 0 ? c.Role : hex, c.Role.Length > 0 ? hex : "", copy, () => Picked?.Invoke(new TastePick(TastePickKind.Colour, c.Hex))));
        }
        if (summary.Fonts.Count > 0) column.Group(Tr("글꼴", "Fonts"));
        foreach (var f in summary.Fonts)
        {
            var row = new StudioRow(TasteFace.Mark(f), f.Family, StudioRow.Meta(string.Join(", ", f.Weights)));
            row.Picked += () => Picked?.Invoke(new TastePick(TastePickKind.Font, f.Family));
            fonts[f.Family] = row;
            column.Add(row);
        }
        Choose(chosen);
    }

    public void Choose(TastePick? chosen)
    {
        foreach (var (id, row) in pieces) row.On = chosen is { Kind: TastePickKind.Piece } && chosen.Key == id;
        foreach (var (hex, row) in colours) row.On = chosen is { Kind: TastePickKind.Colour } && chosen.Key == hex;
        foreach (var (family, row) in fonts) row.On = chosen is { Kind: TastePickKind.Font } && chosen.Key == family;
    }
}
