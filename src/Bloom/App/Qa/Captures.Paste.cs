using System.IO;
using System.Text;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set paste`: words with line breaks pasted on the search line and in 빠른 AI (FoldedLines): the bar with every
/// line on one line, spaces between, then the quick AI's conversation with those words as the user's message on their
/// lines (put in the conversation as a send would, no AI asked). In paste.txt what the box holds and what an AI gets.
internal static partial class Captures
{
    private static async Task PasteScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        string pasted = En ? "Sum this up in three lines\r\nThe first paragraph.\nThe second paragraph.\n" : "이 글을 세 줄로 요약해 줘\r\n첫째 문단입니다.\n둘째 문단입니다.\n";
        string sent = "";
        foreach (var (mode, name) in new[] { (Mode.Root, "p1-search"), (Mode.Chat, "p2-quick-ai") })
        {
            w.Go(mode);
            await Task.Delay(300);
            w.QaPaste(pasted);
            await Snap(w, dir, $"dark-{name}");
            sent = FoldedLines.Unfold(w.QaQueryText).Trim();
            log.AppendLine($"{mode}: box «{w.QaQueryText.Replace(FoldedLines.Mark, '·')}» (· = a line break shown as a space) → AI «{sent.Replace("\n", "\\n")}»");
            w.QaQuery("");
        }
        var t = host.Chats.New();
        t.Messages.Add(new ChatMessage { Role = "user", Text = sent });
        w.ShowChat(t);
        await Snap(w, dir, "dark-p3-sent");
        await File.WriteAllTextAsync(Path.Combine(dir, "paste.txt"), log.ToString());
    }
}
