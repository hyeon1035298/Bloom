using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set labchatlive`: one real Device Frames run on Claude Sonnet at its lowest level (it asks the user's Claude
/// once, a little of the plan's usage) with a made-up dashboard picture, off-screen at 1440 × 900: 실험 채팅 captured
/// every few seconds while the answer streams in, then the run done with its step opened. What came (thinking, text,
/// how long, how it ended) is in labchatlive.txt.
internal static partial class Captures
{
    /// A short answer streams in a few seconds: a shot this often while it runs, this many at most.
    private static readonly TimeSpan LiveShotEvery = TimeSpan.FromMilliseconds(600);

    private const int LiveShotsMost = 60;

    private static async Task LabChatLiveRun(Host host, Launcher w, string dir)
    {
        string l = En ? "en" : "ko";
        var log = new StringBuilder();
        Settings.Current.LabOn = true;
        Settings.Save();
        Settings.Flush();
        Theme.Apply("dark");
        string picture = Path.Combine(dir, "dashboard.png");
        SavePng(Dashboard(), picture);

        var s = LabStore.New(LabKind.Frames);
        s.Ai = new LabAiChoice("claude", "sonnet", "low");
        LabStore.Save(s);
        var cw = new ChatWindow(host, host.Chats.New()) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = LabChatWindowWidth, Height = LabChatWindowHeight };
        cw.Show();
        async Task Cap(string name) => await cw.Dispatcher.InvokeAsync(() => cw.Capture(Path.Combine(dir, $"{l}-{name}.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        var view = (FramesView)LabViews.Create(s, cw);
        cw.ShowViewForQa(view);
        var started = DateTime.UtcNow;
        var run = view.StartForQa(picture);
        for (int n = 1; !run.IsCompleted && n <= LiveShotsMost; n++)
        {
            await Task.WhenAny(run, Task.Delay(LiveShotEvery));
            if (!run.IsCompleted) await Cap($"lcl{n:00}-running");
        }
        await run;
        log.AppendLine($"took {(DateTime.UtcNow - started).TotalSeconds:0}s, status {s.Status}, error {s.Error ?? "none"}");
        await Task.Delay(400);
        await Cap("lcl-done");
        cw.OpenLabStepsForQa();
        await Task.Delay(400);
        await Cap("lcl-done-opened");
        foreach (var e in LabChat.Of(s).Entries)
            log.AppendLine($"{e.Kind} {e.Name} end={e.End} took={e.Took}s thinking={e.Thinking?.Length ?? 0} text={e.Text.Length} model={e.Model} effort={e.Effort} error={e.Error}");
        cw.Close();
        await File.WriteAllTextAsync(Path.Combine(dir, "labchatlive.txt"), log.ToString());
    }
}
