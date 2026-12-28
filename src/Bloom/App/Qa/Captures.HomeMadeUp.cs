using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// The home over made-up numbers, which the sets that press and drag in it draw (HomeEdit, HomeThrow, HomeTasks).
internal static partial class Captures
{
    /// Blocks on in the made-up home, each with its column and its rows (0: it has no count).
    private static readonly (string Key, int Column, int Count)[] UsualHome =
        [("usage", 0, 0), ("tokens", 0, 0), ("tokenchart", 0, 0), ("tokenmodels", 0, 3), ("timers", 1, 3), ("threads", 1, 3), ("clipboard", 2, 3), ("favorites", 2, 0)];

    /// `run` over the made-up home in the style and the theme of the settings, then everything as it was; what it checks goes
    /// into `name`.txt.
    private static async Task OnMadeUpHome(Host host, Launcher w, string dir, string name, Func<Func<string, Task>, Action<string, bool>, Task> run)
    {
        var log = new StringBuilder();
        var pc = PcSwitches.Now;
        var link = MadeUpT3(host);
        async Task Take(string shot)
        {
            w.Go(Mode.Root, "");
            w.Refresh(true);
            await Task.Delay(150);
            await Snap(w, dir, shot);
        }
        try
        {
            PcSwitches.Now = HomePc();
            Engine.ForgetPcForQa();
            for (int i = 0; i < 60 && !host.Apps.Ready; i++) await Task.Delay(100);
            AiUsage.SetForQa(MadeUpAccounts());
            TokenStats.SetForQa(TokenDemo.View);
            var focus = Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddMinutes(15).AddSeconds(41));
            focus.Started = DateTimeOffset.Now.AddMinutes(-9).ToUnixTimeMilliseconds();
            Timers.Add("reminder", Tr("디자인 리뷰", "Design review"), DateTime.Today.AddDays(2).AddHours(15));
            Timers.Add("reminder", Tr("치과", "Dentist"), DateTime.Today.AddDays(5).AddHours(10));
            host.Chats.Threads.Clear();
            var (login, sales) = (LogThread("qa-login"), LogThread("qa-sales"));
            (login.Title, sales.Title, sales.Model) = (Tr("로그인 범위 정하기", "Scope the login rework"), Tr("3분기 매출 정리", "Q3 sales summary"), AiModels.Gpt("gpt-6"));
            login.Messages[^1].ApprovalWait = true;
            foreach (var (t, minutes) in new[] { (login, 0), (LogThread("qa-log"), 0), (sales, 4) })
            {
                t.Updated = DateTimeOffset.Now.AddMinutes(-minutes).ToUnixTimeMilliseconds();
                host.Chats.Threads.Add(t);
            }
            SetHome(UsualHome);
            Theme.Apply(Settings.Current.Theme);
            await run(Take, (what, ok) => log.AppendLine($"{(ok ? "ok    " : "FAILED")} {what}"));
        }
        finally
        {
            RealT3(host, link);
            PcSwitches.Now = pc;
            Engine.ForgetPcForQa();
            TokenStats.Attach(null);
            File.WriteAllText(Path.Combine(dir, name + ".txt"), log.ToString());
        }
    }

    /// Only `blocks` on the home, in this order.
    private static void SetHome(IEnumerable<(string Key, int Column, int Count)> blocks)
    {
        Settings.Current.Home = [.. Home.Kinds.Select(k => new HomeWidget { Key = k.key, On = false, Column = k.column })];
        foreach (string key in new[] { TokenViews.Summary, TokenViews.Chart, TokenViews.Models }) Home.SetPeriod(key, nameof(TokenPeriod.Month));
        string? above = null;
        foreach (var (key, column, count) in blocks)
        {
            Home.AddAt(key, above, null, column, Home.MaxColumns);
            if (count > 0 && Home.Count(Home.Of(key)!) > 0) Home.SetCount(key, count);
            above = key;
        }
    }

    private static UsageAccount[] MadeUpAccounts()
    {
        DateTime now = DateTime.Now, soon = now.AddHours(3).AddMinutes(12), later = now.AddDays(3).AddHours(5);
        UsageLimit Hours(double percent) => new(Tr("5시간", "5-hour"), percent, soon, UsageLimit.SessionMins);
        UsageLimit Week(double percent) => new(Tr("주간", "Weekly"), percent, later, UsageLimit.WeekMins);
        return
        [
            new("Claude", "Ultra", [Hours(68), Week(53)], now) { Id = AiAccounts.DefaultClaude, Who = "work@example.com" },
            new("ChatGPT", "Pro 100", [Week(79)], now) { Id = AiAccounts.DefaultChatGpt },
            new("Gemini", null, [Hours(57), Week(38)], now) { Id = AiAccounts.DefaultGemini },
        ];
    }
}
