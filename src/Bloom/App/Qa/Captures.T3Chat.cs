using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set t3chat`: the AI chat window with made-up conversations, threads and projects (Captures.ChatData), nothing
/// asked of T3 (QuietT3 keeps the made-up thread list intact and refuses every send): a new chat, a conversation, a turn
/// that runs a command, a question, an approval to give in T3 and an answer that made files, dark and light.
/// `t3chat-glass`: the same in 글래스. `t3chat-sizes`: longer pages, the smallest window, a large one, and the picker cards.
/// `t3chat-sizes-glass`: those in 글래스. The open pickers are `--qa-set pickers` (Captures.Pickers).
internal static partial class Captures
{
    private const double ChatWidth = 1240, ChatHeight = 796, ChatLargeWidth = 2560, ChatLargeHeight = 1400;

    /// A local catalog for the account and handoff pickers; all other reads stay busy or disconnected.
    private sealed class QuietT3 : IT3Link
    {
        public bool Present => true;
        public bool Offline { get; set; }

        /// What a new chat's page finds said last in these threads: a question they wait on, or their last message.
        public Dictionary<string, string> Said { get; init; } = [];
        public Dictionary<string, string> Asked { get; init; } = [];

        public Task<T3Agent.Got> Look(string lane, string tool, JsonObject arguments, CancellationToken ct)
        {
            if (!Offline && lane.StartsWith("said:", StringComparison.Ordinal) && Said.TryGetValue(lane["said:".Length..], out string? words))
                return Task.FromResult(new T3Agent.Got(new JsonObject
                {
                    ["items"] = new JsonArray(new JsonObject { ["position"] = 0, ["itemId"] = "said", ["type"] = "assistant_message", ["status"] = "completed", ["text"] = words }),
                }, ""));
            if (!Offline && tool == "orchestrator_capabilities")
                return Task.FromResult(new T3Agent.Got(JsonNode.Parse("""
                    {"providers":[
                        {"providerInstanceId":"claudeAgent","displayName":"Claude","driverKind":"claudeAgent","models":[{"id":"claude-opus-5-5"},{"id":"claude-sonnet-5-5"}]},
                        {"providerInstanceId":"codex","displayName":"Codex","driverKind":"codex","models":[{"id":"gpt-6"}]}]}
                    """), ""));
            return Task.FromResult(new T3Agent.Got(null, Offline ? "t3-off" : "busy"));
        }
        public Task<T3Agent.Got> Act(string tool, JsonObject arguments, CancellationToken ct) => Task.FromResult(new T3Agent.Got(null, "t3-off"));
        public Task<T3Agent.Sent> Say(string thread, string text, string clientRequestId, string? requestId, CancellationToken ct) => Task.FromResult(new T3Agent.Sent(false, "t3-off"));
        public Task<T3Agent.Sent> Answer(string thread, IReadOnlyDictionary<string, string> given, string requestId, CancellationToken ct) => Task.FromResult(new T3Agent.Sent(false, "t3-off"));
        public Task<T3Agent.Sent> Stop(string thread, CancellationToken ct) => Task.FromResult(new T3Agent.Sent(false, "t3-off"));
        public Task<(string RequestId, List<(string Id, CardQuestion Question)> Questions)?> Pending(string thread, CancellationToken ct) =>
            Task.FromResult<(string, List<(string, CardQuestion)>)?>(Asked.TryGetValue(thread, out string? asked) ? ("said", [("said", new CardQuestion(asked, "", [], false))]) : null);
    }

    /// Every way a model of T3's can be set, for the model picker's cards.
    private static T3Catalog ChatCatalog()
    {
        var gpt = new T3Option("reasoningEffort", ["low", "medium", "high", "xhigh", "max", "ultra", "persistent"], "medium");
        var speed = new T3Option("serviceTier", ["default", "priority"], "default");
        var cyber = new T3Option("cyberAccessProgram", ["standard"], "standard");
        var level = new T3Option("effort", ["low", "medium", "high", "xhigh", "max"], "medium");
        var code = new T3Option("ultracode", ["false", "true"], null, true);
        var fast = new T3Option("fastMode", ["false", "true"], null, true);
        return new T3Catalog([
            new("codex", "codex", "Codex", true, [
                new("gpt-6.3-astra", null, [gpt, speed, cyber]),
                new("gpt-6.2-sol", null, [gpt, speed with { Values = ["default", "priority", "ultrafast"] }, cyber]),
                new("gpt-6.1-terra", "GPT-6.1 Terra", [gpt, speed, cyber]),
                new("gpt-6-luna", null, [gpt, speed, cyber])]),
            new("claudeAgent", "claudeAgent", "Claude", true, [
                new("claude-opus-5-5", "Claude Opus 5.5", [level, code, fast]),
                new("claude-sonnet-5-5", "Claude Sonnet 5.5", [level, code]),
                new("claude-fable-5-2", "Claude Fable 5.2", [level, code]),
                new("claude-haiku-5-5", "Claude Haiku 5.5", [level])]),
            new("pi", "pi", "Pi", true, [new("pi", "Pi", [])]),
            new("local", "acpRegistry", "Local", true, [new("local", "Local", [])]),
        ]);
    }

    /// `looks`: the 스타일 whose pages are drawn in both themes; null: the other sizes, the longer pages and the pickers,
    /// in the 스타일 `sizesIn`.
    private static async Task T3ChatScreens(Host host, Launcher w, string dir, string? looks, string sizesIn = UiStyle.DefaultKey)
    {
        string l = Lang.Code;
        var t3 = host.Chats.T3;
        var s = Settings.Current;
        var kept = (t3.Link, T3Usage.FolderOf, s.T3Pick, s.T3Project, s.T3Link, s.AiViaT3, s.UsageFromT3, s.UiStyle);
        var past = host.Chats.Threads.ToList(); // the demo's own, away for the pictures
        string usage = Path.Combine(dir, "usage");
        Directory.CreateDirectory(usage);
        foreach (var (id, driver, used, days) in new[] { ("claudeAgent", "claudeAgent", 47, 4), ("codex", "codex", 21, 2) })
            await File.WriteAllTextAsync(Path.Combine(usage, id + ".json"), PickersUsage(id, driver, used, DateTime.UtcNow.AddDays(days).AddHours(1)));
        var quiet = new QuietT3();
        var rows = ChatRows();
        T3Row Of(string id) => rows.Find(r => r.Id == id)!;
        ChatWindow? cw = null;
        try
        {
            t3.Link = quiet;
            T3Usage.FolderOf = () => usage;
            (s.T3Link, s.UsageFromT3, s.T3Pick, s.T3Project) = (true, true, null, "p1");
            t3.SetForQa(rows, ChatProjects, ChatCatalog());
            var talk = QuickTalk();
            var made = ChatMade(Path.Combine(dir, "made"));
            var files = ChatMadeFiles(Path.Combine(dir, "made"));
            host.Chats.Threads.Clear();
            host.Chats.Threads.Add(talk);
            host.Chats.Threads.AddRange(QuickPast().Skip(1));
            var running = t3.ChatForQa(Of("qa-a1"), ChatRunning());
            var asking = t3.ChatForQa(Of("qa-a2"), ChatAsking(), ChatQuestion());
            var approval = t3.ChatForQa(Of("qa-c1"), ChatApproving(), approval: true);
            cw = new ChatWindow(host, talk) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = ChatWidth, Height = ChatHeight };
            cw.Show();
            var window = cw;
            async Task Cap(string name)
            {
                await Task.Delay(350);
                await window.Dispatcher.InvokeAsync(() => window.Capture(Path.Combine(dir, $"{l}-{name}.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }
            async Task Show(ChatThread t, string name)
            {
                window.Open(t);
                await Cap(name);
            }
            SettingEffects.UiStyle(looks ?? sizesIn);
            foreach (string theme in looks is null ? [] : new[] { "dark", "light" })
            {
                Theme.Apply(theme);
                string look = (looks == UiStyle.DefaultKey ? "" : looks + "-") + theme;
                await Show(talk, $"{look}-1-talk");
                await Show(host.Chats.New(), $"{look}-2-new");
                await Show(asking, $"{look}-3-question");
                await Show(running, $"{look}-4-running");
                await Show(made, $"{look}-5-made");
                await Show(approval, $"{look}-6-approval");
                await Show(t3.Draft(), $"{look}-7-t3-new");
            }
            if (looks is not null) return;
            Theme.Apply("dark");
            await Show(files, "dark-8-files");
            await Show(t3.ChatForQa(Of("qa-a2"), ChatAsking(), ChatQuestions()), "dark-9-questions");
            (cw.Width, cw.Height) = (cw.MinWidth, cw.MinHeight);
            await Show(talk, "dark-small-1-talk");
            await Show(host.Chats.New(), "dark-small-2-new");
            await Show(asking, "dark-small-3-question");
            await Show(running, "dark-small-4-running");
            await Show(made, "dark-small-5-made");
            (cw.Width, cw.Height) = (ChatLargeWidth, ChatLargeHeight);
            await Show(talk, "dark-large-1-talk");
            await Show(host.Chats.New(), "dark-large-2-new");
            await Show(running, "dark-large-4-running");
            (cw.Width, cw.Height) = (ChatWidth, ChatHeight);

            s.AiViaT3 = true;
            var draft = host.Chats.New();
            draft.T3ProjectKey = "p2";
            await Show(draft, "dark-t3-6-bloom");
            void Menu(ChatThread t, bool quick, string name)
            {
                // Render the actual menu card off-screen without opening a desktop popup.
                var menu = new T3ModelMenu(t3, t, quick, () => true, _ => { }, () => { }, () => { });
                var card = menu.Build();
                MenuCard.Open(card);
                card.Margin = new Thickness(0);
                card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                card.Arrange(new Rect(card.DesiredSize));
                Shots.Save(card, Path.Combine(dir, $"{l}-{name}.png"));
            }
            draft.Model = "t3:codex/gpt-6.3-astra";
            draft.T3Options = T3Wire.Options(JsonNode.Parse("""{"reasoningEffort":"persistent","serviceTier":"priority"}"""));
            Menu(draft, false, "dark-t3-8-codex");
            await Show(draft, "dark-t3-9-selected");
            draft.Model = "t3:claudeAgent/claude-opus-5-5";
            draft.T3Options = T3Wire.Options(JsonNode.Parse("""{"effort":"high","ultracode":true}"""));
            w.ShowChat(draft);
            await Snap(w, dir, $"{l}-dark-t3-10-quick");
            Menu(draft, true, "dark-t3-11-claude");
            Theme.Apply("light");
            Menu(draft, false, "light-t3-11-claude");
            Theme.Apply("dark");
            cw.Open(asking);
            cw.Draft("login.tsx", null);
            quiet.Offline = true;
            await t3.CheckConnection();
            cw.SendChat(); // not a send: the text must remain in the input
            await Cap("dark-t3-7-offline");
        }
        finally
        {
            cw?.Close();
            (t3.Link, T3Usage.FolderOf, s.T3Pick, s.T3Project, s.T3Link, s.AiViaT3, s.UsageFromT3, s.UiStyle) = kept;
            host.Chats.Threads.Clear();
            host.Chats.Threads.AddRange(past);
            t3.SetForQa(new List<T3Row>(), new List<T3Project>());
        }
    }
}
