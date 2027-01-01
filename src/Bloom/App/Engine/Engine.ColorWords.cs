using System.Collections.Generic;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// Colours typed on the search line beyond a single code (TypedColor): two colours to compare, and colour words.
/// A code ("#E05A8A #FFFFFF", "oklch(…) vs white") is never an ordinary search, so its answer stays on top with the other
/// answers to the typed line; a word ("남색", "coral", "blue-500", "코랄 대 남색") may be one, so its answer goes below
/// the results and the files (ResultOrder.Loose).
internal sealed partial class Engine
{
    /// Two colours with a code among them: their contrast, on top.
    private Section? TypedContrast(string text) =>
        ColorPair.Read(text) is { Coded: true } pair ? new Section(Tr("대비", "Contrast")) { Items = { ContrastItem(pair) } } : null;

    /// A colour word, or two colours named by words: below the results and the files.
    private Section? RootColorWords(string text)
    {
        if (ColorBook.Parse(text) is not null) return null; // a code: TypedColor answered it on top
        if (ColorWords.Find(text) is { } word)
        {
            var item = FromColor(word.Color, "color:word:" + ColorCss.Hex(word.Color));
            string name = ColorBook.Name(word.Color);
            item.Subtitle = word.Label == name ? name : $"{word.Label}, {name}";
            item.PrimaryLabel = Tr("색 보기", "View color");
            item.StayOpen = true;
            var c = word.Color;
            item.Run = () => host.ShowColor(c);
            return new Section(Tr("색", "Color")) { OrderKey = ResultOrder.Loose, Items = { item } };
        }
        if (ColorPair.Read(text) is { Coded: false } pair) return new Section(Tr("대비", "Contrast")) { OrderKey = ResultOrder.Loose, Items = { ContrastItem(pair) } };
        return null;
    }

    /// Two colours' WCAG 2 contrast: both as the swatch, the ratio with two decimals and its grade (ContrastGrade).
    private ResultItem ContrastItem(ColorPair pair)
    {
        string ratio = pair.RatioText, grade = ContrastGrade.Label(pair.Ratio);
        string first = ColorCss.Hex(pair.First), second = ColorCss.Hex(pair.Second);
        var both = ColorBook.Stripes(new[] { pair.First, pair.Second });
        var actions = new List<ActionItem>();
        foreach (var c in new[] { pair.First, pair.Second })
            actions.Add(new() { Title = Tr($"{ColorBook.Hex(c)}에서 다시 추천", $"More suggestions from {ColorBook.Hex(c)}"), Glyph = G.Palette, StayOpen = true, Run = () => host.ShowColor(c) });
        return new ResultItem
        {
            Id = $"color:contrast:{first}:{second}",
            Kind = ItemKind.Command,
            Title = ratio,
            Subtitle = $"{grade}, {first}, {second}",
            Icon = IconSpec.Swatch(both),
            PrimaryLabel = Tr("결과 복사", "Copy result"),
            PrimaryGlyph = G.Copy,
            Run = () => Launch.Copy(ratio),
            Detail = () => new Detail { Fill = both }
                .Add(Tr("대비", "Contrast"), ratio).Add(Tr("등급", "Grade"), grade)
                .Add(ColorBook.Name(pair.First), first).Add(ColorBook.Name(pair.Second), second),
            MoreActions = () => actions,
        };
    }
}
