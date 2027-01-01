using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set chatstates`: what the other sets of the AI chat window do not reach, in the style of the data folder's
/// settings, off-screen and never sent: a conversation of hundreds of messages (its end, its middle, an answer that
/// streams in at its end), the window maximized on the conversation and on the lab, and one window whose style is switched
/// while it is open beside one opened in that style (the pairs `<from>-to-<to>-*` and `fresh-<to>-*` are the same
/// picture). How long it took to open and to draw one more piece of the answer is in chatstates.txt. A maximized window
/// covers a monitor: run the set on a desktop of its own.
internal static partial class Captures
{
    private const int LongTurns = 150, ShortTurns = 3, StreamSteps = 16;

    private static async Task ChatStateScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        Settings.Current.LabOn = true;
        Theme.Apply("dark");
        ChatThread longOne = Talk("qa-hundreds", LongTurns), shortOne = Talk("qa-short", ShortTurns);
        host.Chats.Threads.InsertRange(0, new[] { longOne, shortOne });

        ChatWindow Open(ChatThread t)
        {
            var cw = new ChatWindow(host, t) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = LabWidth, Height = LabHeight };
            cw.Show();
            return cw;
        }

        var watch = Stopwatch.StartNew();
        var cw = Open(longOne);
        await cw.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
        log.AppendLine($"opened with {longOne.Messages.Count} messages: {watch.ElapsedMilliseconds} ms");
        async Task Cap(ChatWindow of, string name)
        {
            await Task.Delay(500);
            await of.Dispatcher.InvokeAsync(() => of.Capture(Path.Combine(dir, name + ".png")), DispatcherPriority.ApplicationIdle);
        }
        await Cap(cw, "long-end");
        var view = Find<ChatView>(cw)!;
        view.ScrollTo(longOne.Messages[LongTurns]);
        view.UpdateLayout();
        view.ScrollBy(60);
        await Cap(cw, "long-middle");
        await Streamed(cw, view, longOne, log);
        await Cap(cw, "long-streaming");
        longOne.Messages[^1].Streaming = false;
        await File.WriteAllTextAsync(Path.Combine(dir, "chatstates.txt"), log.ToString());

        cw.WindowState = WindowState.Maximized;
        await Cap(cw, "maximized-talk");
        cw.ShowLab();
        var job = SavedJobs().GetValueOrDefault(LabKind.ImagePrompt);
        if (job is not null)
        {
            cw.OpenSessionForQa(job);
            await Cap(cw, "maximized-lab");
        }
        cw.Close();

        string was = Settings.Current.UiStyle;
        try
        {
            foreach (var (from, to) in new[] { (UiStyle.DefaultKey, UiStyle.GlassKey), (UiStyle.GlassKey, UiStyle.DefaultKey) })
            {
                Switch(from);
                var kept = Open(shortOne);
                await Pages(kept, null);
                Switch(to);
                await Pages(kept, $"{from}-to-{to}");
                kept.Close();
                var fresh = Open(shortOne);
                await Pages(fresh, $"fresh-{to}");
                fresh.Close();
            }
        }
        finally
        {
            Switch(was);
        }

        // the conversation, a job and 모두 보기, each looked at; `name` null: only looked at
        async Task Pages(ChatWindow of, string? name)
        {
            of.Open(shortOne);
            await (name is null ? Task.Delay(300) : Cap(of, name + "-talk"));
            if (job is null) return;
            of.ShowLab();
            of.OpenSessionForQa(job);
            await (name is null ? Task.Delay(300) : Cap(of, name + "-lab"));
            of.StudioForQa.ShowHome(false);
            await (name is null ? Task.Delay(300) : Cap(of, name + "-home"));
        }
    }

    private static void Switch(string style)
    {
        Settings.Current.UiStyle = style;
        UiStyle.RaiseChanged();
        Theme.Apply("dark");
    }

    /// One more answer at the end of `t`, a few words at a time, each piece drawn before the next one comes.
    private static async Task Streamed(ChatWindow cw, ChatView view, ChatThread t, StringBuilder log)
    {
        var reply = new ChatMessage { Role = "assistant", Text = "", Streaming = true };
        t.Messages.Add(new ChatMessage { Role = "user", Text = Tr("이어서 표로도 정리해 줘", "Put it in a table too") });
        t.Messages.Add(reply);
        view.Show(t);
        List<double> made = [], laid = [], idle = [];
        for (int i = 0; i < StreamSteps; i++)
        {
            reply.Text += (i > 0 && i % 8 == 0 ? "\n\n" : "") + Tr("시간대별로 나눈 값을 다시 확인하는 중입니다. ", "Checking the values of each hour once more. ");
            var watch = Stopwatch.StartNew();
            view.UpdateNow(t);
            made.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            cw.UpdateLayout();
            laid.Add(watch.Elapsed.TotalMilliseconds);
            watch.Restart();
            await cw.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ApplicationIdle);
            idle.Add(watch.Elapsed.TotalMilliseconds);
        }
        foreach (var (what, took) in new[] { ("made", made), ("laid out", laid), ("drawn and at rest", idle) })
        {
            took.Sort();
            log.AppendLine($"one more piece of an answer, {what}: median {took[took.Count / 2]:0.0} ms, slowest {took[^1]:0.0} ms");
        }
    }

    /// `turns` questions, each with an answer; a table, a list or code in every third.
    private static ChatThread Talk(string id, int turns)
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var t = new ChatThread { Id = id, Title = Tr("서버 로그 정리", "Server log notes"), Model = "sonnet", Created = now, Updated = now };
        string[] more =
        [
            Tr("\n\n| 시간 | 에러 |\n|---|---|\n| 02시 | 41 |\n| 03시 | 287 |\n| 04시 | 58 |", "\n\n| Hour | Errors |\n|---|---|\n| 02 | 41 |\n| 03 | 287 |\n| 04 | 58 |"),
            Tr("\n\n- **03:12** 시간 초과 시작\n- **03:40** 재시도가 겹침\n- **04:05** 평소 수준", "\n\n- **03:12** timeouts start\n- **03:40** retries pile up\n- **04:05** back to normal"),
            "\n\n```bash\ngrep ERROR server.log | cut -c12-13 | sort | uniq -c\n```",
        ];
        for (int i = 0; i < turns; i++)
        {
            t.Messages.Add(new ChatMessage { Role = "user", Text = Tr($"{i + 1}번째 로그에서 에러가 몰린 시간대를 찾아줘", $"Find when the errors piled up in log {i + 1}") });
            t.Messages.Add(new ChatMessage { Role = "assistant", Text = Tr("오전 3시에서 4시 사이에 에러가 가장 많습니다. 정기 백업이 도는 시간과 겹칩니다.", "Most errors fall between 3 and 4 am, when the backup runs.") + more[i % more.Length] });
        }
        return t;
    }
}
