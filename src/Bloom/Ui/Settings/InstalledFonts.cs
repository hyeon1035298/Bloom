using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Markup;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// The font families installed on this PC, for a choice of font (설정 > 애드온 > 작업표시줄 > 숨김 아일랜드 > 글꼴): each by the
/// name it is asked for by (what an add-on stores; DirectWrite finds a family by any of its names) and the name it gives
/// in Bloom's language. Read once, on first use; vertical (@) families are left out.
internal static class InstalledFonts
{
    private static List<FontFamily>? families;
    private static (string lang, IReadOnlyList<(string name, string shown)> list)? named;

    /// The families, sorted by the name shown.
    public static IReadOnlyList<(string name, string shown)> All
    {
        get
        {
            if (named is { } n && n.lang == Lang.Code) return n.list;
            families ??= Fonts.SystemFontFamilies.Where(f => !f.Source.StartsWith('@')).ToList();
            var tag = XmlLanguage.GetLanguage(Lang.Code switch { "ko" => "ko-KR", "ja" => "ja-JP", "zh" => "zh-CN", _ => "en-US" });
            var list = families
                .Select(f => (name: f.Source, shown: f.FamilyNames.TryGetValue(tag, out string? own) && own.Length > 0 ? own : f.Source))
                .DistinctBy(f => f.name, StringComparer.OrdinalIgnoreCase)
                .OrderBy(f => f.shown, StringComparer.Create(CultureInfo.CurrentCulture, true))
                .ToList();
            named = (Lang.Code, list);
            return list;
        }
    }
}
