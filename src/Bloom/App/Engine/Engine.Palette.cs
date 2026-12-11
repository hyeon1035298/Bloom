using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// 컬러 팔레트: the colours of a picture (Bloom Lens › 7, the drawing bar's 팔레트, or one kept in the colour history) —
/// the swatches, the one picked with the gradients the colour picker shows for a colour, 전체 복사, the palettes kept.
internal sealed partial class Engine
{
    public List<Section> PaletteView()
    {
        if (host.Palette is not { Colors.Count: > 0 } p)
        {
            var none = new Section(Tr("컬러 팔레트", "Color Palette"));
            none.Items.Add(new ResultItem { Id = "palette:none", Kind = ItemKind.Info, Title = Tr("팔레트 없음", "No palette"), Subtitle = Tr("Enter로 영역 고르기", "Press Enter to select region"), Icon = IconSpec.Of(G.Palette), PrimaryLabel = Tr("고르기", "Select"), Run = () => host.StartLens("palette") });
            var empty = new List<Section> { none };
            if (SavedPalettes(null, 5) is { } kept) empty.Add(kept);
            return empty;
        }
        // every part below goes by the order shown (SwatchOrder): the band, ← →, the picked colour and 전체 복사
        var order = p.Shown;
        var colors = order.ConvertAll(x => x.Color);
        int at = Math.Clamp(p.Selected, 0, colors.Count - 1);
        var c = colors[at];
        string hex = ColorBook.Hex(c);
        // a palette collected in a screen pick keeps the pick's order, and its equal shares say nothing: none shown
        bool picks = p.Saved.Picked;
        string note = p.Busy ? Tr("색 추출 중…", "Extracting colors…") : Tr($"{colors.Count}색", $"{colors.Count} colors");
        string orderName = OrderName(p.Order, picks);
        var sections = new List<Section>
        {
            new(null)
            {
                Widget = () =>
                {
                    // − n + asks for one fewer or more than the count asked for last, which it shows once its colours come
                    int shown = p.Count;
                    return Ui.PaletteViews.Header(note, orderName, near => host.Window.Choose(Tr("색 순서", "Color order"), OrderChoices(p), near), shown, p.CanRemake ? n => _ = host.SetPaletteCount(p.Count + n - shown) : null);
                },
            },
        };
        // the band is the picked colour's row (Enter copies its HEX), 전체 복사's buttons the next row (Enter: its choices)
        var picked = new Section(null);
        var now = FromColor(c, "palette:color:" + hex);
        now.Subtitle = picks ? $"{ColorBook.Name(c)} · {ColorBook.Rgb(c)}" : $"{ColorBook.Name(c)} · {ColorBook.Rgb(c)} · {Ui.PaletteViews.Percent(order[at].Share)}";
        now.StayOpen = true;
        now.Run = () => Copied(ColorCodes.Hex(c), ColorFormatActions.Copied(ColorCodes.Hex(c)));
        // Ctrl+K on the band: the colour's own formats, then the four orders
        var formats = now.MoreActions;
        now.MoreActions = () => (formats?.Invoke() ?? new List<ActionItem>()).Concat(OrderChoices(p)).ToList();
        bool busy = p.Busy;
        now.Data = (Func<ResultItem, Ui.Row>)(item => Ui.PaletteViews.BandRow(item, order, at, busy, !picks, i => host.PickSwatch(i, true)));
        picked.Items.Add(now);
        picked.Items.Add(new ResultItem
        {
            Id = "palette:copy",
            Kind = ItemKind.Command,
            Title = Tr("전체 복사", "Copy all"),
            Subtitle = Tr("HEX 목록 · CSS 변수 · 팔레트 이미지(PNG)", "HEX list · CSS variables · Palette image (PNG)"),
            Icon = IconSpec.Swatch(ColorBook.Stripes(colors)),
            PrimaryLabel = Tr("고르기", "Select"),
            StayOpen = true,
            Run = () => host.Window.Choose(Tr($"전체 복사 · {colors.Count}색", $"Copy All · {colors.Count} colors"), CopyChoices(colors)),
            MoreActions = () => CopyChoices(colors),
            Data = (Func<ResultItem, Ui.Row>)(item => Ui.PaletteViews.CopyRow(item, CopyChoices(colors))),
        });
        sections.Add(picked);
        sections.AddRange(Suggestions(c));
        if (SavedPalettes(p.Saved, 5) is { } others) sections.Add(others);
        return sections;
    }

    /// The orders the palette view offers (the header's control, Ctrl+K), the one shown checked.
    internal List<ActionItem> OrderChoices(PaletteShow p) => SwatchOrder.All
        .Select(o => new ActionItem { Title = OrderName(o, p.Saved.Picked), Glyph = o == p.Order ? G.Check : G.Sort, StayOpen = true, Run = () => host.SetPaletteOrder(o) })
        .ToList();

    /// An order's name; the order as kept is pick order for a palette collected in a screen pick.
    private static string OrderName(string order, bool picks) => order switch
    {
        SwatchOrder.Smooth => Tr("부드럽게 이어지게", "Smooth flow"),
        SwatchOrder.Lightness => Tr("밝기 순", "By lightness"),
        SwatchOrder.Hue => Tr("색상 순", "By hue"),
        _ => picks ? Tr("찍은 순", "By pick order") : Tr("많이 차지한 순", "By dominance"),
    };

    /// 전체 복사's choices: the HEX codes, CSS variables, or the palette as a picture with each HEX under its swatch.
    private List<ActionItem> CopyChoices(List<Color> colors) => new()
    {
        new() { Title = Tr("HEX 목록", "HEX list"), Glyph = G.Copy, StayOpen = true, Run = () => Copied(ColorCodes.HexList(colors), ColorFormatActions.CopiedHexes(colors.Count)) },
        new() { Title = Tr("CSS 변수 (--color-1: …)", "CSS variables (--color-1: …)"), Glyph = G.Code, StayOpen = true, Run = () => Copied(ColorCodes.CssVariables(colors), Tr($"CSS 변수 {colors.Count}개 복사 완료", $"Copied {colors.Count} CSS variables")) },
        new()
        {
            Title = Tr("팔레트 이미지 (PNG · HEX 표시)", "Palette image (PNG · with HEX)"),
            Glyph = G.Camera,
            StayOpen = true,
            Run = () => host.Window.ShowToast(Launch.Copied(Launch.CopyDrawn(Ui.PaletteViews.Picture(colors)), Tr("팔레트 이미지 복사 완료 · Ctrl+V로 붙여넣으세요", "Palette image copied · Press Ctrl+V to paste"))),
        },
    };

    private void Copied(string text, string toast) => host.Window.ShowToast(Launch.Copied(Launch.Copy(text), toast));

    /// The palettes kept in the colour history (but `except`, the one shown), newest first; Enter opens one again.
    private Section? SavedPalettes(SavedPalette? except, int count)
    {
        var s = new Section(Tr("최근 팔레트", "Recent Palettes"), Tr("Enter 다시 열기", "Enter to reopen"));
        foreach (var saved in ColorBook.Current.Palettes.Where(x => !ReferenceEquals(x, except)).Take(count)) s.Items.Add(FromPalette(saved));
        return s.Items.Count > 0 ? s : null;
    }

    private ResultItem FromPalette(SavedPalette saved)
    {
        var colors = saved.Read().ConvertAll(x => x.Color);
        return new ResultItem
        {
            Id = "palette:saved:" + saved.At.Ticks.ToString(System.Globalization.CultureInfo.InvariantCulture),
            Kind = ItemKind.Command,
            Title = string.Join("  ", colors.Take(5).Select(ColorBook.Hex)) + (colors.Count > 5 ? "  …" : ""),
            Subtitle = Tr($"{colors.Count}색 · {Ago(saved.At)}", $"{colors.Count} colors · {Ago(saved.At)}"),
            Icon = IconSpec.Swatch(ColorBook.Stripes(colors)),
            PrimaryLabel = Tr("열기", "Open"),
            StayOpen = true,
            Run = () => host.OpenPalette(saved),
            MoreActions = () => CopyChoices(colors),
        };
    }
}
