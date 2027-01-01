using System;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set homeusage`: the home's AI usage block over made-up accounts at its least height, a little more and high, in
/// the style of the settings: the kinds of limits an account can have, across the home, across two columns and in a narrow
/// one, what stands in the place of limits, and 홈 편집.
internal static partial class Captures
{
    /// A home of three columns, the first 360 wide in a launcher of its usual width.
    private static readonly double[] NarrowFirst = [0.29, 0.645];

    private static async Task HomeUsageScreens(Host host, Launcher w, string dir)
    {
        DateTime now = DateTime.Now, soon = now.AddHours(3).AddMinutes(12), later = now.AddDays(3).AddHours(5);
        UsageLimit Hours(double used) => new(Tr("5시간", "5-hour"), used, soon, UsageLimit.SessionMins);
        UsageLimit Week(double used) => new(Tr("주간", "Weekly"), used, later, UsageLimit.WeekMins);
        UsageLimit Model(double used) => new(Tr("Fable 주간", "Fable weekly"), used, later, UsageLimit.WeekMins, "Fable");
        UsageAccount[] kinds =
        [
            new("Claude", "Ultra", [Week(47), Model(18)], now) { Id = AiAccounts.DefaultClaude },
            new("ChatGPT", "Pro 100", [Hours(36), Week(21)], now) { Id = AiAccounts.DefaultChatGpt },
            new("Gemini", null, [Week(62)], now) { Id = AiAccounts.DefaultGemini },
            new("Claude", "Ultra", [Hours(32), Week(47), Model(18)], now) { Id = "qa-three", Kind = "claude", OtherPc = true },
            new("Claude", "Ultra", [Hours(32), Week(47), Model(96)], now) { Id = "qa-near", Kind = "claude", OtherPc = true },
        ];
        UsageAccount[] states =
        [
            new("Claude", "Max", [Hours(32), Week(47)], now) { Id = AiAccounts.DefaultClaude },
            new("OpenAI API", null, [], now) { Id = "qa-api", Kind = "chatgpt", Balance = new(Tr("잔액", "Balance"), "$128.40", Tr("OpenAI 잔액", "OpenAI balance")) },
            new("Gemini", null, [Hours(8), Week(97)], now.AddHours(-30)) { Id = "qa-far", Kind = "gemini", OtherPc = true },
            new("ChatGPT", "Plus", [], now) { Id = AiAccounts.DefaultChatGpt },
        ];
        UsageAccount[] pages =
        [
            new("Gemini", "Pro", [Hours(8), Week(22), new("Claude/GPT 5시간", 40, soon, UsageLimit.SessionMins, "Claude/GPT"), new("Claude/GPT 주간", 91, later, UsageLimit.WeekMins, "Claude/GPT")], now) { Id = AiAccounts.DefaultGemini },
            new("Claude", "Max", [Hours(8), Week(22)], now.AddMinutes(-40)) { Id = AiAccounts.DefaultClaude, Who = "work@example.com" },
            new("Claude", "Ultra", [Hours(68), Week(0)], now) { Id = "qa-side", Kind = "claude", OtherPc = true, Who = "side@example.com" },
        ];
        (Settings.Current.HomeColumnCount, Settings.Current.HomeSplit3) = (3, NarrowFirst);
        async Task Take(string name, UsageAccount[] accounts, int span, params double?[] rows)
        {
            AiUsage.SetForQa(accounts);
            SetHome([("usage", 0, 0), ("timers", 1, 3), ("clipboard", 2, 3), ("favorites", 2, 0)]);
            Home.SetSpan("usage", span);
            int down = (accounts.Length + 3) / 4;
            foreach (var row in rows)
            {
                Settings.Current.HomeRoom = 0; // convert this sample's height rather than reusing the last grid
                Home.SetHeight("usage", row is { } high ? high * down + 10 * (down - 1) : null);
                w.Go(Mode.Root, "");
                w.Refresh(true);
                await Snap(w, dir, $"{name}-{(row is { } r ? r.ToString("0", System.Globalization.CultureInfo.InvariantCulture) : "own")}");
            }
        }
        Theme.Apply("dark");
        await Take("dark-all", kinds, 3, null, 130, 200, 240);
        await Take("dark-two", kinds[..3], 2, null, 130, 200);
        await Take("dark-column", kinds[..3], 1, null, 130, 200);
        await Take("dark-near", kinds[2..], 1, null, 200);
        await Take("dark-pages", pages, 1, null, 200);
        await Take("dark-pages-wide", pages, 3, null, 200);
        w.ToggleHomeEdit();
        await Take("edit-column", kinds[..3], 1, null, 200);
        await Take("edit-all", kinds, 3, [null]);
        w.ToggleHomeEdit();
        AiUsage.FailForQa(AiAccounts.DefaultClaude); // it stays failed, so this comes last
        await Take("dark-states", states, 3, null, 200);
        await Take("dark-states-column", states[..3], 1, null, 200);
    }
}
