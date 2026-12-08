using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ocr;

/// The 자동 reading language with RapidOCR: the text picks the recognition model, not only Bloom's or Windows' language.
/// A reading starts with one model; when most of its lines score low the picture is in another script, and those lines
/// are read again with the other models, each line keeping the best. The model that won most lines is read with first
/// next time, so a page in another script is read again only once; on a page in more than one script the other models
/// that won lines read its unsure lines again each time (RapidOcr). Measured on screen samples: a model reading its own script scores 0.93 and up, another script mostly under 0.77; the Korean model reads English
/// at 0.93 or more, so a Korean and English screen is never read twice.
internal static class AutoModels
{
    /// A line scoring under this may be in another script.
    public const float Sure = 0.9f;

    /// Lines are read again only when at least this share of them is under Sure: a few unsure lines are small or blurred
    /// text of the same script, which another model reads no better (a Chinese page read by its own model: 26%).
    public const double ForeignShare = 0.5;

    /// The recognition models, in the order they are tried.
    public static readonly IReadOnlyList<string> Models = OcrLanguages.All.Select(l => l.Model).Distinct().ToArray();

    /// A line read as fewer characters than this per box height of its width dropped most of its text: another script,
    /// whatever its score. A model reading another script may keep one sign at a high score (the Korean model reads a
    /// Japanese line as "?" at 0.93); its own script reads at 1.25 characters or more (measured, plan).
    public const double MinCharsPerHeight = 0.4;

    /// How sure a line's reading is: its score, or 0 when it is too short for its box.
    public static float Trust((string text, float score) read, PixelBox box) =>
        read.text.Trim().Length < (box.X1 - box.X0) / (double)Math.Max(1, box.Y1 - box.Y0) * MinCharsPerHeight ? 0 : read.score;

    /// Whether a reading's lines (their Trust) say the picture is in another script.
    public static bool LooksForeign(IReadOnlyList<float> trust) =>
        trust.Count > 0 && trust.Count(s => s < Sure) >= trust.Count * ForeignShare;

    /// The models to read unsure lines with after `first`: the automatic language's own model first (when `first` is
    /// one remembered from before), then the rest in Models' order.
    public static IEnumerable<string> Others(string first, string own) =>
        new[] { own }.Concat(Models).Distinct().Where(m => m != first);

    /// The model most lines were read with, `first` when it ties.
    public static string Winner(IReadOnlyList<string> byLine, string first) =>
        byLine.Count == 0 ? first : byLine.GroupBy(m => m).OrderByDescending(g => g.Count()).ThenBy(g => g.Key == first ? 0 : 1).First().Key;

    /// The Chinese model's text is Japanese when at least this share of its kana and Han characters is kana. Not any
    /// kana: a Chinese page reads a few signs as kana (a Taobao screen: 2 of 1085).
    public const double KanaShare = 0.1;

    /// The language a reading is said to be in: the automatic language when its own model read it, else the first listed
    /// language of the model, Japanese for the Chinese model's text with KanaShare kana.
    public static OcrLanguage LanguageOf(string model, OcrLanguage automatic, string text)
    {
        if (model == automatic.Model) return automatic;
        if (model == "ch")
        {
            int kana = text.Count(IsKana), han = text.Count(IsHan);
            return OcrLanguages.Find(kana > 0 && kana >= (kana + han) * KanaShare ? "ja" : "zh")!;
        }
        return OcrLanguages.All.First(l => l.Model == model);
    }

    private static bool IsKana(char c) => c is >= '぀' and <= 'ヿ';

    private static bool IsHan(char c) => c is >= '一' and <= '鿿';
}
