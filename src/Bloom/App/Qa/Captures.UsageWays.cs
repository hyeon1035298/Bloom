using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set usageways`: the home's AI usage over five made-up accounts with up to three limits on a page, in each layout, with
/// a gauge for every limit and for the main one alone, in a column of the home and across all of it, each at the heights a
/// hand gives it; five with two at the most, whose names are the user's; then one account by itself.
internal static partial class Captures
{
    private static async Task UsageWayScreens(Host host, Launcher w, string dir)
    {
        if (!host.Opt.Demo) throw new InvalidOperationException("Use --demo for the usage scenes.");
        var home = HomeState.Now();
        var s = Settings.Current;
        var saved = (w.Width, w.Height, s.UsageLeft, s.HomeSidebarHidden, s.UsageLayout, s.UsageEveryLimit);
        var now = DateTime.Now;
        var (soon, later) = (now.AddHours(3), now.AddDays(4));
        UsageLimit Hours(double used) => new(Tr("5시간", "5-hour"), used, soon, UsageLimit.SessionMins);
        UsageLimit Week(double used) => new(Tr("주간", "Weekly"), used, later, UsageLimit.WeekMins);
        UsageLimit Fable(double used) => new("Fable " + Tr("주간", "Weekly"), used, later, UsageLimit.WeekMins, "Fable");
        const string other = "Claude/GPT";
        List<UsageAccount> accounts =
        [
            new("ChatGPT", "Pro 200", [Week(10)], now) { Id = "qa-gpt1", Kind = "chatgpt", OtherPc = true },
            new("ChatGPT", "Pro 200", [Week(16)], now) { Id = "qa-gpt2", Kind = "chatgpt", OtherPc = true, Who = "side@example.com" },
            new("Claude", "Ultra", [Week(63), Fable(100)], now) { Id = "qa-cl1", Kind = "claude", OtherPc = true },
            new("Claude", "Max", [Hours(32), Week(5), Fable(9)], now) { Id = "qa-cl2", Kind = "claude", OtherPc = true, Who = "side@example.com" },
            new("Gemini", null, [Hours(3), Week(13), new($"{other} 5시간", 0, null, UsageLimit.SessionMins, other), new($"{other} 주간", 0, null, UsageLimit.WeekMins, other)], now) { Id = "qa-gem", Kind = "gemini", OtherPc = true },
        ];
        try
        {
            (s.UsageLeft, s.HomeSidebarHidden) = (true, true);
            Theme.Apply("dark");
            (w.Width, w.Height) = (1291, 1010);
            AiUsage.SetForQa([.. accounts]);
            foreach (var layout in new[] { UsageLayout.Lines, UsageLayout.Beside })
                foreach (var (wide, high) in new[] { (5, 8), (5, 11), (5, 6), (5, 4), (12, 3), (12, 4), (12, 5), (12, 8), (4, 8) })
                    await Put($"{UsageLayouts.Key(layout)}", layout, true, wide, high);
            foreach (var (wide, high) in new[] { (5, 8), (5, 4), (12, 3) }) await Put("main", UsageLayout.Auto, false, wide, high);
            AiUsage.SetForQa([accounts[0] with { Who = Tr("회사", "Work") }, accounts[1] with { Who = Tr("개인", "Home") }, accounts[2] with { Who = Tr("영상", "Video") },
                accounts[2] with { Id = "qa-cl3", Limits = [Week(41), Fable(27)], Who = Tr("개인", "Home") }, accounts[4]]);
            foreach (var layout in new[] { UsageLayout.Lines, UsageLayout.Beside })
                foreach (var (wide, high) in new[] { (5, 8), (5, 6), (12, 4), (12, 5), (12, 7) })
                    await Put($"few-{UsageLayouts.Key(layout)}", layout, true, wide, high);
            AiUsage.SetForQa([accounts[3]]);
            foreach (var (wide, high) in new[] { (5, 3), (5, 4), (5, 5), (3, 3), (3, 4), (3, 5) }) await Put("one", UsageLayout.Auto, true, wide, high);

            async Task Put(string name, UsageLayout layout, bool every, int wide, int high)
            {
                (s.UsageLayout, s.UsageEveryLimit) = (UsageLayouts.Key(layout), every);
                HomeWidget[] cards =
                [
                    new() { Key = "notes", W = 12 - wide, H = high },
                    new() { Key = "usage", X = 12 - wide, W = wide, H = high, Own = true },
                    new() { Key = "timers", W = 12, H = 3 },
                ];
                if (wide == 12) cards = cards[1..];
                var off = Home.Kinds.Where(k => cards.All(c => c.Key != k.key)).Select(k => new HomeWidget { Key = k.key, On = false });
                new HomeState(Home.Ordered([.. cards, .. off]), 2, 0.5, null, 14).PutBack();
                await Shot(w, dir, $"{Lang.Code}-{name}-w{wide}-h{high}", Mode.Root, "");
            }
        }
        finally
        {
            (w.Width, w.Height, s.UsageLeft, s.HomeSidebarHidden, s.UsageLayout, s.UsageEveryLimit) = saved;
            home.PutBack();
        }
    }
}
