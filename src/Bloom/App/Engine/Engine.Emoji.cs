using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The emoji view, with the symbols: every one as a picture, in groups, or those that a search in Korean or English
/// finds. Enter pastes into the window that was in front.
internal sealed partial class Engine
{
    /// The most a search shows.
    private const int MostSymbols = 80;

    public List<Section> EmojiView(string text)
    {
        if (text.Trim().Length > 0) return [FoundSymbols(Symbols.Find(text, MostSymbols))];
        return SymbolGroups.All().ConvertAll(g =>
        {
            var s = new Section(g.Title) { Grid = true, Tab = g.Tab };
            s.Items.AddRange(g.Entries.Select(FromSymbol));
            return s;
        });
    }

    private Section FoundSymbols(List<SymbolEntry> found)
    {
        if (found.Count == 0)
        {
            var none = new Section(null);
            none.Empty = new(G.Search, Tr("찾은 이모지나 기호가 없습니다", "No matching emoji or symbols"), Tr("다른 말이나 영어로 찾아보세요 (heart, arrow).", "Try another word or search in English (heart, arrow)."));
            return none;
        }
        int n = found.Count;
        var s = new Section(n >= MostSymbols ? Tr($"결과 {n}개 이상", $"{n}+ results") : n == 1 ? Tr("결과 1개", "1 result") : Tr($"결과 {n}개", $"{n} results")) { Grid = true };
        s.Items.AddRange(found.Select(FromSymbol));
        return s;
    }

    /// The root search: a line starting with ":" (":하트", ":fire") lists emoji right there.
    internal Section? RootSymbols(string text)
    {
        string t = text.TrimStart();
        if (t.Length < 2 || t[0] != ':') return null;
        var found = Symbols.Find(t[1..], 8);
        if (found.Count == 0) return null;
        var s = new Section(Tr("이모지와 기호", "Emoji and symbols"), Tr("Enter 붙여넣기", "Enter to paste"));
        foreach (var e in found) s.Items.Add(FromSymbol(e));
        return s;
    }

    public ResultItem FromSymbol(SymbolEntry e)
    {
        string ch = e.Char;
        string id = "sym:" + ch;
        return new ResultItem
        {
            Id = id,
            Kind = ItemKind.Symbol,
            Title = e.Name,
            Subtitle = e.Emoji ? null : ch,
            Accessory = e.Emoji ? Tr("이모지", "Emoji") : Tr("기호", "Symbol"),
            Icon = IconSpec.Symbol(ch, e.Emoji),
            PrimaryLabel = Tr("붙여넣기", "Paste"),
            PrimaryGlyph = G.Paste,
            Run = () =>
            {
                Usage.Touch(id);
                _ = host.Clipboard.PasteText(ch);
            },
            MoreActions = () => [SymbolCopy(e), SymbolCode(e)],
            Steps = () => [SymbolCode(e), SymbolCopy(e)],
            Detail = () => SymbolDetail(e),
        };
    }

    private static ActionItem SymbolCopy(SymbolEntry e) => new()
    {
        Title = Tr("복사만 하기", "Copy only"),
        Keys = "Ctrl+Enter",
        Glyph = G.Copy,
        Run = () =>
        {
            Usage.Touch("sym:" + e.Char);
            Launch.Copy(e.Char);
        },
    };

    private static ActionItem SymbolCode(SymbolEntry e) => new() { Title = Tr($"코드 복사 ({e.Code})", $"Copy code ({e.Code})"), SideLabel = Tr("코드 복사", "Copy code"), Glyph = G.Copy, Run = () => Launch.Copy(e.Code) };

    /// An emoji or symbol large, its code, its name in the other language and the words of its own that its name leaves
    /// out, which the search finds it by too.
    private static Detail SymbolDetail(SymbolEntry e)
    {
        var d = new Detail { Symbol = e.Char, SymbolIsEmoji = e.Emoji, Title = e.Name, About = e.Code };
        string other = En ? e.KoreanName : e.EnglishName;
        if (other != e.Name) d.Add(Tr("영어 이름", "Korean name"), other); // one with no Korean words has its English name already
        var own = En || e.Korean.Length == 0 ? e.EnWords : e.KoWords;
        return d.Add(Tr("다른 이름", "Other names"), string.Join(", ", own.Except(e.Name.Split(' '))));
    }
}
