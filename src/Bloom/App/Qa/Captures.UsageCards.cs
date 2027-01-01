using System;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set usagecards`: the home's AI usage in each of its shapes over made-up numbers: in the dark three accounts, then
/// in both themes Claude Max with a Fable week near its limit, a second Claude with no plan and old numbers (its e-mail beside
/// the name), ChatGPT signed out and Gemini, and the same four in a launcher too narrow for their names.
internal static partial class Captures
{
    /// A launcher this wide leaves four cards in a row too little room for "ChatGPT" beside "Pro 200".
    private const double NarrowCardsWidth = 600;

    private static async Task UsageCardScreens(Host host, Launcher w, string dir)
    {
        Settings.Current.Home = null;
        var resets = DateTime.Now.AddHours(3);
        UsageAccount claude = new("Claude", "Max", new() { new("5시간", 32, resets, UsageLimit.SessionMins), new("주간", 47, resets, UsageLimit.WeekMins), new("Fable 주간", 93, resets, UsageLimit.WeekMins, "Fable") }, DateTime.Now) { Id = AiAccounts.DefaultClaude, Who = "work@example.com" },
            chatGpt = new("ChatGPT", "Pro 200", new() { new("주간", 21, resets, UsageLimit.WeekMins) }, DateTime.Now) { Id = AiAccounts.DefaultChatGpt, Who = "work@example.com" },
            side = new("Claude", null, new() { new("5시간", 8, resets, UsageLimit.SessionMins), new("주간", 22, resets, UsageLimit.WeekMins), new("Fable 주간", 3, resets, UsageLimit.WeekMins, "Fable") }, DateTime.Now.AddMinutes(-40)) { Id = "qa-side", Who = "side@example.com" },
            gemini = new("Gemini", null, new() { new("5시간", 43, resets, UsageLimit.SessionMins), new("주간", 8, resets, UsageLimit.WeekMins) }, DateTime.Now) { Id = AiAccounts.DefaultGemini };
        async Task Shapes(string theme, string what)
        {
            Theme.Apply(theme);
            foreach (var shape in UsageShapes.All)
            {
                UsageShapes.Set(shape);
                await Shot(w, dir, $"{theme}-{what}-{UsageShapes.Key(shape)}", Mode.Root, "", 900);
            }
        }
        string was = Settings.Current.UsageShape;
        AiUsage.SetForQa(claude, chatGpt, gemini);
        await Shapes("dark", "usagecards-three");
        AiUsage.SetForQa(claude, chatGpt, side, gemini);
        AiUsage.FailForQa(AiAccounts.DefaultChatGpt);
        foreach (string theme in new[] { "dark", "light" }) await Shapes(theme, "usagecards");
        double wide = w.Width;
        w.Width = NarrowCardsWidth;
        await Shapes("dark", "usagecards-narrow");
        w.Width = wide;
        Settings.Current.UsageShape = was;
    }
}
