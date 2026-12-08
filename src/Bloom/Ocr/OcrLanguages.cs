using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Ocr;

/// A language the screen OCR reads and translation can turn text into: its tag, its name in the UI's language, its
/// English name (shown beside it and searched too), and the RapidOCR recognition model that reads it.
internal sealed record OcrLanguage(string Tag, string Name, string English, string Model);

/// The languages to pick from, for reading (읽을 언어) and for translating into (번역할 언어); "auto" is not one of them.
/// One recognition model reads several: `korean` reads Korean and English, `ch` Chinese, Japanese and English, `latin`
/// the languages written in Latin letters, `th` Thai and English (PP-OCRv5).
internal static class OcrLanguages
{
    public const string Auto = "auto";

    public static readonly IReadOnlyList<OcrLanguage> All = new OcrLanguage[]
    {
        new("ko", Tr("한국어", "Korean"), "Korean", "korean"),
        new("en", Tr("영어", "English"), "English", "latin"),
        new("ja", Tr("일본어", "Japanese"), "Japanese", "ch"),
        new("zh", Tr("중국어", "Chinese"), "Chinese", "ch"),
        new("th", Tr("태국어", "Thai"), "Thai", "th"),
        new("fr", Tr("프랑스어", "French"), "French", "latin"),
        new("de", Tr("독일어", "German"), "German", "latin"),
        new("es", Tr("스페인어", "Spanish"), "Spanish", "latin"),
        new("it", Tr("이탈리아어", "Italian"), "Italian", "latin"),
        new("pt", Tr("포르투갈어", "Portuguese"), "Portuguese", "latin"),
    };

    /// The language a tag names ("en-US" is English), or null for "auto", "" and tags not in the list.
    public static OcrLanguage? Find(string? tag)
    {
        if (tag is not { Length: > 0 } || tag == Auto) return null;
        string head = tag.Split('-')[0];
        return All.FirstOrDefault(l => string.Equals(l.Tag, head, StringComparison.OrdinalIgnoreCase));
    }
}
