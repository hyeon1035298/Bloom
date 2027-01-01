using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-usage: four accounts on the home with a gauge for each of their limits, then the page of AI 사용량 with all of them,
    /// and one account's own, its tokens by the day and added up.
    private static Task UsageClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-usage", async (_, check) =>
    {
        var s = Settings.Current;
        s.HomeSidebarHidden = true;
        (s.UsageLayout, s.UsageEveryLimit) = (UsageLayouts.Key(UsageLayout.Lines), true);
        var now = DateTime.Now;
        UsageLimit Hours(double used) => new(Tr("5시간", "5-hour"), used, now.AddHours(3), UsageLimit.SessionMins);
        UsageLimit Week(double used) => new(Tr("주간", "Weekly"), used, now.AddDays(4), UsageLimit.WeekMins);
        UsageLimit Fable(double used) => new("Fable " + Tr("주간", "Weekly"), used, now.AddDays(4), UsageLimit.WeekMins, "Fable");
        string work = Said("회사", "Work");
        AiAccounts.Find(AiAccounts.DefaultClaude)!.Alias = work;
        var second = new AiAccount { Id = "qa-claude", Kind = "claude", Home = dir, Alias = Said("개인", "Personal") };
        s.AiAccounts.Insert(1, second);
        AiUsage.SetForQa(
        [
            new("Claude", "Ultra", [Hours(32), Week(63), Fable(41)], now) { Id = AiAccounts.DefaultClaude },
            new("Claude", "Max", [Hours(12), Week(27), Fable(9)], now) { Id = second.Id },
            new("ChatGPT", "Pro 200", [Week(84)], now) { Id = AiAccounts.DefaultChatGpt },
            new("Gemini", null, [Hours(3), Week(16)], now) { Id = AiAccounts.DefaultGemini },
        ]);
        ClipNotes();
        using var stage = LauncherStage(w, 1040, 680);
        Theme.Apply("dark");
        SetClipHome(15, ("usage", 0, 7, 9), ("timers", 7, 5, 5), ("notes", 7, 5, 4), ("tokens", 0, 7, 4), ("system", 7, 5, 4));
        w.Go(Mode.Root, "");
        w.Refresh(true);
        await Task.Delay(600);
        // the page once before, so that it is not made while the pointer waits for it
        w.QaOpenUsage();
        await Task.Delay(500);
        Tab(Tr("홈", "Home"));
        await Task.Delay(500);
        check("it begins as " + ClipPlaces(w), true);

        using var clip = Film(stage, dir, "usage");
        await clip.Go(new Point(stage.Size.Width * .52, stage.Size.Height * .6), 0.04);
        await clip.Hold(1.1);
        await Press(Tr("AI 사용량", "AI Usage"), 0.6);
        await clip.Hold(1.4);
        await Press(work, 0.6);
        await clip.Hold(0.8);
        var chart = Seen<TokenActivity>(w.FrameForQa).Last(c => c.IsVisible);
        await clip.Go(chart, 0.5, 0.56, 0.4);
        await clip.Hold(0.5);
        await Press(Tr("누적", "Cumulative"), 0.5);
        await clip.Hold(1.1);
        await Press("ChatGPT", 0.6);
        await clip.Hold(1.2);
        await Press(Tr("홈", "Home"), 0.6);
        await clip.Hold(0.7);
        await Finish(clip, check);

        void Tab(string name) => Invoke(Called(w, name));

        async Task Press(string name, double seconds)
        {
            await clip.Go(Called(w, name), seconds);
            await clip.Press();
        }
    });
}
