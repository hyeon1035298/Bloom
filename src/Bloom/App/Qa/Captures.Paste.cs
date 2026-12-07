using System.IO;
using System.Text;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set paste`: words with line breaks pasted on the search line and in 빠른 AI (FoldedLines): the bar with every
/// line shown on one line, and in paste.txt what the box holds and what an AI would get.
internal static partial class Captures
{
    private static async Task PasteScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        foreach (var (mode, name) in new[] { (Mode.Root, "p1-search"), (Mode.Chat, "p2-quick-ai") })
        {
            w.Go(mode);
            await Task.Delay(300);
            w.QaPaste(Tr("이 글을 세 줄로 요약해 줘\r\n첫째 문단입니다.\n둘째 문단입니다.\n", "Sum this up in three lines\r\nThe first paragraph.\nThe second paragraph.\n"));
            await Snap(w, dir, $"dark-{name}");
            log.AppendLine($"{mode}: box «{w.QaQueryText}» → AI «{FoldedLines.Unfold(w.QaQueryText).Replace("\n", "\\n")}»");
            w.QaQuery("");
        }
        await File.WriteAllTextAsync(Path.Combine(dir, "paste.txt"), log.ToString());
    }
}
