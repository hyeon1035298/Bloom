using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Markup;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// The font families installed on this PC, for a choice of font (설정 > 애드온 > 작업표시줄 > 숨김 아일랜드 > 글꼴): each by the
/// name it is asked for by (what an add-on stores; DirectWrite finds a family by any of its names) and the name it gives
/// in Bloom's language. Read once, on first use or ahead of it off the UI thread (Warm); vertical (@) families are left out.
internal static class InstalledFonts
{
    private static readonly object gate = new(); // Warm's thread and the page may ask at once
    private static int started;
    private static (string lang, IReadOnlyList<(string name, string shown)> list)? named;

    /// The families, sorted by the name shown.
    public static IReadOnlyList<(string name, string shown)> All
    {
        get
        {
            lock (gate)
            {
                string lang = Lang.Code;
                if (named is { } n && n.lang == lang) return n.list;
                var tag = XmlLanguage.GetLanguage(lang switch { "ko" => "ko-KR", "ja" => "ja-JP", "zh" => "zh-CN", _ => "en-US" });
                // Keep the names for the menu, not a FontFamily for every installed font.
                var list = Fonts.SystemFontFamilies
                    .Where(f => !f.Source.StartsWith('@'))
                    .Select(f => (name: f.Source, shown: f.FamilyNames.TryGetValue(tag, out string? own) && own.Length > 0 ? own : f.Source))
                    .DistinctBy(f => f.name, StringComparer.OrdinalIgnoreCase)
                    .OrderBy(f => f.shown, StringComparer.Create(CultureInfo.CurrentCulture, true))
                    .ToList();
                named = (lang, list);
                return list;
            }
        }
    }

    /// Start once when the taskbar page opens, not on every status refresh while it is shown.
    public static void Warm()
    {
        if (Interlocked.Exchange(ref started, 1) != 0) return;
        _ = Task.Run(() =>
        {
            try
            {
                _ = All;
            }
            catch (Exception e)
            {
                Volatile.Write(ref started, 0);
                Log.Error("installed fonts", e);
            }
        });
    }
}
