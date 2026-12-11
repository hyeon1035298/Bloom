using System.IO;
using System.Text;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set colorwords` (fresh data, dark): colours typed on the search line. A CSS Color 4 code on top, a Korean
/// colour word and two colours below the results, a word made of a-f that stays a search, two codes' contrast on top,
/// and the colour view of a translucent code. colorwords.txt lists each line's rows and the colours' names.
internal static partial class Captures
{
    private static async Task ColorWordScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        Theme.Apply("dark");
        // typed samples, not the app's words: no Tr
        var lines = new[] { ("cw01-oklch", "oklch(0.7 0.15 20)"), ("cw02-word", "남색"), ("cw03-facade", "facade"), ("cw04-contrast", "#E05A8A vs white"), ("cw05-word-pair", "코랄 대 남색"), ("cw06-tailwind", "blue-500") };
        foreach (var (name, line) in lines)
        {
            await Shot(w, dir, "dark-" + name, Mode.Root, line, 700);
            log.AppendLine($"{line}: " + string.Join(" | ", w.ResultIdsForQa()));
        }
        await Shot(w, dir, "dark-cw07-alpha-view", Mode.Color, "#E05A8A80", 800);
        foreach (int rgb in new[] { 0xFFFF00, 0xFFA500, 0x000080, 0x8B4513, 0xFFC0CB, 0xF5F5DC, 0x708090 })
        {
            var c = System.Windows.Media.Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
            log.AppendLine($"#{rgb:X6} {ColorBook.Name(c)} {TailwindColors.Nearest(c)}");
        }
        File.WriteAllText(Path.Combine(dir, "colorwords.txt"), log.ToString());
    }
}
