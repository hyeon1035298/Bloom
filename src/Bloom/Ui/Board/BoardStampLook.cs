using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// How a stamp of the built-in pack looks: its icon, its word and its colour with an ink that reads on it (about 7:1).
/// A stamp is a thing put on the board, so it keeps its colours in either theme.
internal sealed record BoardStampLook(char Glyph, string Word, Color Ground, Color Ink)
{
    private const char ThumbUp = '\uE8E1', Question = '\uE897', Pause = '\uE769', Flag = '\uE7C1';

    /// A longer name of a stamp this Bloom does not know is cut.
    private const int LongestWord = 8;

    /// The names the web viewer takes for the same stamps count too. A kind from a newer Bloom shows its name.
    public static BoardStampLook Of(string? kind)
    {
        kind = (kind ?? "").Trim();
        return kind switch
        {
            "approve" or "approved" or "ok" => Green(G.Check, Tr("승인", "Approved")),
            "revise" or "fix" or "edit" => Of(G.Pen, Tr("수정", "Revise"), 0xEE8378, 0x351312),
            "question" or "ask" => Amber(Question, Tr("질문", "Question")),
            "star" => Amber(G.StarFill, Tr("중요", "Important")),
            "idea" => Of(G.Bulb, Tr("아이디어", "Idea"), 0xB49CEF, 0x231B35),
            "check" or "checked" => Of(G.View, Tr("확인", "Checked"), 0x66B5EB, 0x0C2536),
            "good" or "like" => Green(ThumbUp, Tr("좋음", "Good")),
            "hold" => Plain(Pause, Tr("보류", "On hold")),
            "" => Plain(Flag, Tr("표시", "Mark")),
            _ => Plain(Flag, kind.Length > LongestWord ? kind[..LongestWord] : kind),
        };
    }

    private static BoardStampLook Green(char glyph, string word) => Of(glyph, word, 0x4FC47F, 0x10281A);

    private static BoardStampLook Amber(char glyph, string word) => Of(glyph, word, 0xDBAB4C, 0x2F2002);

    private static BoardStampLook Plain(char glyph, string word) => Of(glyph, word, 0xB4B4BA, 0x232324);

    private static BoardStampLook Of(char glyph, string word, int ground, int ink) => new(glyph, word, BoardPaintKit.Rgb(ground), BoardPaintKit.Rgb(ink));
}
