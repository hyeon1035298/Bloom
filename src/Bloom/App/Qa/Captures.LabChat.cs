using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set labchat`: 실험 채팅 beside a started experiment, fed made-up pieces (no AI asked), at 1440 × 900 off-screen:
/// a step thinking and writing live, a step that has had no output yet, the run done with its steps folded and a
/// follow-up with its reply, the steps opened, a follow-up whose step failed (open with its error), the session opened
/// again with its chat read back from chat.jsonl, and a window too narrow for the chat (folded away, then opened from
/// 채팅). Captures `<lang>-lcN-*.png`; checks in labchat.txt (each line ends ok or FAIL).
internal static partial class Captures
{
    private const double LabChatWindowWidth = 1440, LabChatWindowHeight = 900, LabChatNarrowWidth = 1060;

    private static async Task LabChatScreens(Host host, Launcher w, string dir)
    {
        string l = En ? "en" : "ko";
        var log = new StringBuilder();
        void Check(string what, bool ok) => log.AppendLine($"{what}: {(ok ? "ok" : "FAIL")}");
        string K(string ko, string en) => En ? en : ko;
        Settings.Current.LabOn = true;
        Settings.Save();
        Settings.Flush();
        Theme.Apply("dark");

        var s = LabStore.New(LabKind.Taste);
        s.Title = "example.com";
        s.Rounds = 2;
        s.Ai = new LabAiChoice("claude", "opus", "xhigh");
        s.Status = LabStatus.Running;
        LabStore.Save(s);
        var cw = new ChatWindow(host, host.Chats.New()) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = LabChatWindowWidth, Height = LabChatWindowHeight };
        cw.Show();
        async Task Cap(string name)
        {
            await Task.Delay(500);
            await cw.Dispatcher.InvokeAsync(() => cw.Capture(Path.Combine(dir, $"{l}-{name}.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }
        var view = new QaChatView(s, cw);
        cw.ShowViewForQa(view);
        var chat = LabChat.Of(s);
        var now = DateTime.UtcNow;

        // 측정 ended, 쓰기 thinking and writing live
        var measure = chat.Begin(TasteStage.Measure.Name());
        measure.Entry.At = now.AddSeconds(-233); // started before 쓰기 (the chat file is read back in this order)
        measure.End(LabStatus.Done);
        var write = chat.Begin(TasteStage.Write.Name(), s.Ai);
        write.Entry.At = now.AddSeconds(-192);
        await Task.Run(async () =>
        {
            foreach (string piece in K("좌우 여백이 64 정도로 넓고 제목은 굵은 산세리프입니다. 색은 바탕 회색과 빨강 한 가지로 보이니 색 표는 두 줄로 충분합니다.",
                "The side margins are wide, about 64, and the headings are a bold sans serif. The colours look like a grey ground and one red, so two rows of swatches will do.").Split(' '))
            {
                write.Thinking(piece + " ");
                await Task.Delay(8);
            }
            foreach (string line in QaCanvasLines()) write.Text(line + "\n");
        });
        await Cap("lc1-running");
        Check("running: the chat beside the screen, the composer at its foot", cw.LabChatForQa is (true, true, true));

        // 쓰기 done, 검사 found three, 1회차 of 고치기 with no output yet
        write.End(LabStatus.Done);
        var check = chat.Begin(TasteStage.Check.Name());
        check.End(LabStatus.Done, note: Tr($"고칠 곳 {3}개", $"{3} to fix"));
        chat.Round(1);
        var fix = chat.Begin(TasteStage.Fix.Name(), s.Ai);
        await Cap("lc2-waiting");

        // the run done, then a follow-up and its reply
        fix.End(LabStatus.Done, answer: string.Join("\n", QaCanvasLines().Take(24)));
        chat.Begin(TasteStage.Check.Name()).End(LabStatus.Done, note: Tr("통과", "Passed"));
        view.End();
        chat.User(K("제목 글씨를 조금 더 크게 해 줘", "Make the heading a little bigger"), []);
        var change = chat.Begin(Tr("바꾸기", "Change"), s.Ai);
        change.Text("<h1 class=\"t-display\">Display 52</h1>\n");
        change.End(LabStatus.Done);
        chat.Reply(K("제목 크기를 40에서 52로 키우고, 그 아래 줄 간격을 맞췄습니다.", "Raised the heading from 40 to 52 and evened the spacing under it."));
        await Cap("lc3-done");
        cw.OpenLabStepsForQa();
        await Cap("lc4-opened");

        // a follow-up whose step fails
        chat.User(K("색을 하나 더 넣어 줘", "Add one more colour"), ["palette.png"]);
        var failed = chat.Begin(Tr("바꾸기", "Change"), s.Ai);
        string error = K("Claude 사용량 한도에 도달했습니다. 한도가 풀린 뒤 다시 시도하세요.", "You have reached your Claude usage limit. Try again once it resets.");
        failed.End(LabStatus.Failed, error);
        chat.Reply(error); // the reply the screen gives is the step's error: not said twice
        await Cap("lc5-failed");
        var before = chat.Entries;
        Check("a failed step's error is not said again as a reply", before[^1].Kind == LabChatEntry.StepKind);

        // opened again: the chat read back from its file
        var other = LabStore.New(LabKind.Frames);
        other.Title = "other";
        other.Status = LabStatus.Done;
        LabStore.Save(other);
        cw.OpenSessionForQa(other);
        LabChat.Forget(s.Folder);
        var saved = LabStore.All().First(x => x.Id == s.Id);
        cw.OpenSessionForQa(saved);
        await Cap("lc6-reopened");
        var after = LabChat.Of(saved).Entries;
        Check("reopened: the same entries in the same order", after.Count == before.Count && after.Select(e => e.Kind + e.Name + e.Text + e.End).SequenceEqual(before.Select(e => e.Kind + e.Name + e.Text + e.End)));
        Check("reopened: the failed step keeps its error", after.Any(e => e.End == LabStatus.Failed && e.Error == error));
        log.AppendLine($"chat.jsonl lines: {File.ReadAllLines(Path.Combine(s.Folder, LabChat.FileName)).Length}, entries: {after.Count}");

        // a narrow window: the chat folds away, 채팅 on the bar opens it over the screen
        cw.Width = LabChatNarrowWidth;
        await Cap("lc7-narrow");
        Check("narrow: the chat folded away, the composer under the screen", cw.LabChatForQa is (false, false, false));
        Check("narrow: 채팅 on the bar", cw.LabBarForQa.Contains(Tr("채팅", "Chat")));
        cw.ToggleLabChatForQa();
        await Cap("lc8-narrow-open");
        Check("narrow, 채팅 pressed: the chat over the screen with the composer", cw.LabChatForQa is (false, true, true));
        cw.ToggleLabChatForQa();
        cw.Width = LabChatWindowWidth;
        await Task.Delay(400);
        Check("wide again: beside the screen", cw.LabChatForQa is (true, true, true));

        cw.Close();
        await File.WriteAllTextAsync(Path.Combine(dir, "labchat.txt"), log.ToString());
    }

    /// The canvas an AI writes for Extract Taste, a few dozen lines of it.
    private static IEnumerable<string> QaCanvasLines()
    {
        yield return "<!doctype html>";
        yield return "<html lang=\"en\">";
        yield return "<head>";
        yield return "  <meta charset=\"utf-8\">";
        yield return "  <title>Taste: example.com</title>";
        yield return "  <style>";
        yield return "    :root { --ground: #f1f1f3; --ink: #222; --red: #d84a4a; }";
        yield return "    body { margin: 0; padding: 64px; background: var(--ground); color: var(--ink); }";
        yield return "    .t-display { font: 800 52px/1.1 Inter, sans-serif; }";
        yield return "    .t-title { font: 600 24px/1.3 Inter, sans-serif; }";
        yield return "    .t-body { font: 400 14px/1.6 Inter, sans-serif; }";
        yield return "    .swatches { display: flex; gap: 8px; }";
        yield return "  </style>";
        yield return "</head>";
        yield return "<body>";
        yield return "  <section class=\"colours\">";
        yield return "    <h2>Colour</h2>";
        yield return "    <div class=\"swatches\">";
        yield return "      <i style=\"background: #d84a4a\"></i>";
        yield return "      <i style=\"background: #2b2b2f\"></i>";
        yield return "      <i style=\"background: #8a8a90\"></i>";
        yield return "    </div>";
        yield return "  </section>";
        yield return "  <section class=\"type-scale\">";
        yield return "    <h2>Type</h2>";
        yield return "    <p class=\"t-display\">Display 52 / 1.1</p>";
        yield return "    <p class=\"t-title\">Title 24 / 1.3</p>";
        yield return "    <p class=\"t-body\">Body 14 / 1.6</p>";
        yield return "  </section>";
    }

    /// A started lab screen for 실험 채팅's QA: the working panel while its run "runs", a line once it ended.
    private sealed class QaChatView : LabView
    {
        private readonly LabWorkingPanel working = new() { Margin = new Thickness(0, 120, 0, 0), VerticalAlignment = VerticalAlignment.Top };
        private bool running = true;

        public QaChatView(LabSession session, ILabHost host) : base(session, host)
        {
            Children.Add(working);
            working.Show(null, DateTime.Now.AddSeconds(-233));
            Host.Saved(Session);
        }

        public override bool Busy => running;

        public void End()
        {
            running = false;
            working.Rest();
            Children.Clear();
            Children.Add(new TextBlock { Text = Session.Title, Margin = new Thickness(32), Foreground = Theme.P.TextDim });
            Session.Status = LabStatus.Done;
            Host.Saved(Session);
        }

        public override void Stop() => running = false;

        public override Task<string?> FollowUp(string text, IReadOnlyList<string> files, CancellationToken ct) => Task.FromResult<string?>(null);
    }
}
