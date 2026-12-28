using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// What block `key` is drawn with on its sheets (HomeBlockScreens): the name each state adds to its picture's, and what
    /// brings it about. One that has no other states is drawn as it is.
    private static IEnumerable<(string Name, Action Set)> StatesOf(string key) => key switch
    {
        "aiwork" => WorkStates(),
        "usage" => UsageStates(),
        // the hours of a day, and a month, whose days off are fainter
        TokenViews.Summary or TokenViews.Chart => [("", () => { }), ("-month", () => Home.SetPeriod(key, nameof(TokenPeriod.Month)))],
        _ => [("", () => { })],
    };

    private static IEnumerable<(string, Action)> WorkStates()
    {
        var jobs = HomeSamples.Work;
        void Jobs(int count, int waiting)
        {
            Settings.Current.Notices = true;
            Notices.TurnsForQa([.. jobs.Take(count).Select((t, i) => t with { Waiting = i < waiting })]);
        }
        yield return ("", () => Jobs(5, 1));
        yield return ("-two-wait", () => Jobs(4, 2));
        yield return ("-one", () => Jobs(1, 1));
        yield return ("-calm", () => Jobs(5, 0));
        yield return ("-calm-one", () => Jobs(1, 0));
        yield return ("-none", () => Jobs(0, 0));
    }

    /// Every shape with one account, two, three and five, and with four of which none is as usual: a limit nearly used up,
    /// one signed out, an API key's balance, and old numbers on two pages.
    private static IEnumerable<(string, Action)> UsageStates()
    {
        DateTime now = DateTime.Now, soon = now.AddHours(3), later = now.AddDays(4).AddHours(2);
        UsageLimit Hours(double left) => new(UsageLimit.Window(UsageLimit.SessionMins), 100 - left, soon, UsageLimit.SessionMins);
        UsageLimit Week(double left) => new(UsageLimit.Window(UsageLimit.WeekMins), 100 - left, later, UsageLimit.WeekMins);
        UsageLimit Model(double left) => new("Fable 주간", 100 - left, later, UsageLimit.WeekMins, "Fable");
        UsageAccount[] usual =
        [
            new(Tr("개인", "Home"), "Pro 100", [Week(79)], now) { Id = "sample:1", Kind = "chatgpt" },
            new(Tr("작업", "Work"), "Pro 100", [Week(62)], now) { Id = "sample:2", Kind = "chatgpt" },
            new("회사", "Ultra", [Hours(68), Week(53), Model(82)], now) { Id = "sample:3", Kind = "claude" },
            new("Claude", "Ultra", [Hours(36), Week(29), Model(60)], now) { Id = "sample:4", Kind = "claude" },
            new("Gemini", null, [Hours(57), Week(38)], now) { Id = "sample:5", Kind = "gemini" },
        ];
        UsageAccount[] odd =
        [
            new("Claude", "Max", [Hours(4), Week(53), Model(7)], now) { Id = "sample:6", Kind = "claude", Who = "work@example.com" },
            new("ChatGPT", "Pro 200", [Week(6)], now) { Id = AiAccounts.DefaultChatGpt },
            new("API", null, [], now) { Id = "sample:7", Balance = new UsageBalance(Tr("남은 금액", "Balance"), "$12.40", "") },
            new("Claude", null, [Hours(92), Week(78), new("Claude/GPT 5시간", 40, soon, UsageLimit.SessionMins, "Claude/GPT"), new("Claude/GPT 주간", 91, later, UsageLimit.WeekMins, "Claude/GPT")], now.AddMinutes(-40)) { Id = "sample:8", Kind = "gemini", Who = "side@example.com" },
        ];
        void Show(UsageShape shape, IEnumerable<UsageAccount> accounts)
        {
            (Settings.Current.UsageLeft, Settings.Current.UsageShape) = (true, UsageShapes.Key(shape));
            AiUsage.SetForQa([.. accounts]);
        }
        foreach (var shape in UsageShapes.All)
        {
            string name = "-" + UsageShapes.Key(shape);
            foreach (int count in new[] { 1, 2, 3, 5 }) yield return ($"{name}-{count}", () => Show(shape, usual.Take(count)));
            yield return (name + "-odd", () =>
            {
                Show(shape, odd);
                AiUsage.FailForQa(AiAccounts.DefaultChatGpt);
            }
            );
            yield return (name + "-odd-one", () => Show(shape, odd.Take(1)));
        }
        yield return ("-none", () => Show(UsageShape.Gauge, []));
    }
}
