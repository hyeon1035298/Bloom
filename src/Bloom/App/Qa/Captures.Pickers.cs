using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set pickers`: the folder and the model picker open over quick AI, the chat window and T3에서 이어 하기, with
/// T3's projects, models and usage made up (nothing is asked of T3 and none of its files are read), then over Bloom's
/// own models; dark, light and 글래스.
internal static partial class Captures
{
    private const double PickersWidth = 1240, PickersHeight = 796;

    /// T3's answer to what it can run: five AIs, one with two accounts, with the options a real one has.
    private const string PickersCatalog = """
        {"providers":[
          {"providerInstanceId":"claudeAgent","displayName":"Claude","driverKind":"claudeAgent","models":[
            {"id":"claude-opus-5-5","label":"Claude Opus 5.5","favorite":true,"options":[{"id":"effort","values":["low","medium","high","xhigh","max"],"default":"high"},{"id":"ultracode","values":[false,true]},{"id":"fastMode","values":[false,true]}]},
            {"id":"claude-sonnet-5-5","label":"Claude Sonnet 5.5","favorite":true,"options":[{"id":"effort","values":["low","medium","high","xhigh","max"],"default":"high"},{"id":"ultracode","values":[false,true]}]},
            {"id":"claude-haiku-5-5","label":"Claude Haiku 5.5","options":[]},
            {"id":"claude-fable-5-2","label":"Claude Fable 5.2","options":[{"id":"effort","values":["low","medium","high","xhigh","max"],"default":"high"},{"id":"ultracode","values":[false,true]}]}]},
          {"providerInstanceId":"claudeWork","displayName":"Claude 업무","driverKind":"claudeAgent","models":[
            {"id":"claude-opus-5-5","label":"Claude Opus 5.5","favorite":true,"options":[{"id":"effort","values":["low","medium","high","xhigh","max"],"default":"high"},{"id":"ultracode","values":[false,true]}]}]},
          {"providerInstanceId":"codex","displayName":"ChatGPT","driverKind":"codex","models":[
            {"id":"gpt-6.3-astra","favorite":true,"options":[{"id":"reasoningEffort","values":["low","medium","high","xhigh","max","ultra"],"default":"medium"},{"id":"serviceTier","values":["default","priority","ultrafast"],"default":"default"},{"id":"cyberAccessProgram","values":["standard"],"default":"standard"}]},
            {"id":"gpt-6.2-sol","favorite":true,"options":[{"id":"reasoningEffort","values":["low","medium","high","xhigh","max","ultra"],"default":"medium"},{"id":"serviceTier","values":["default","priority"],"default":"default"}]}]},
          {"providerInstanceId":"local","displayName":"Local","driverKind":"acpRegistry","models":[{"id":"local","label":"Local","options":[]}]}]}
        """;

    /// Answers with the catalog above and reports everything else as busy.
    private sealed class PickersT3 : IT3Link
    {
        public bool Present => true;
        public Task<T3Agent.Got> Look(string lane, string tool, JsonObject arguments, CancellationToken ct) =>
            Task.FromResult(tool == "orchestrator_capabilities" ? new T3Agent.Got(JsonNode.Parse(PickersCatalog), "") : new T3Agent.Got(null, "busy"));
        public Task<T3Agent.Got> Act(string tool, JsonObject arguments, CancellationToken ct) => Task.FromResult(new T3Agent.Got(null, "t3-off"));
        public Task<T3Agent.Sent> Say(string thread, string text, string clientRequestId, string? requestId, CancellationToken ct) => Task.FromResult(new T3Agent.Sent(false, "t3-off"));
        public Task<T3Agent.Sent> Answer(string thread, IReadOnlyDictionary<string, string> given, string requestId, CancellationToken ct) => Task.FromResult(new T3Agent.Sent(false, "t3-off"));
        public Task<T3Agent.Sent> Stop(string thread, CancellationToken ct) => Task.FromResult(new T3Agent.Sent(false, "t3-off"));
        public Task<(string RequestId, List<(string Id, CardQuestion Question)> Questions)?> Pending(string thread, CancellationToken ct) => Task.FromResult<(string, List<(string, CardQuestion)>)?>(null);
    }

    /// What T3 last read of an account, in the shape of its cache file.
    private static string PickersUsage(string id, string driver, int used, DateTime? resets = null) => new JsonObject
    {
        ["instanceId"] = id,
        ["driver"] = driver,
        ["usageLimits"] = new JsonObject
        {
            ["checkedAt"] = DateTime.UtcNow.ToString("o"),
            ["windows"] = new JsonArray(new JsonObject { ["id"] = "week", ["kind"] = "weekly", ["usedPercent"] = used, ["windowDurationMins"] = UsageLimit.WeekMins, ["resetsAt"] = resets?.ToString("o") }),
        },
    }.ToJsonString();

    private static async Task PickerScreens(Host host, Launcher w, string dir)
    {
        string l = Lang.Code;
        var t3 = host.Chats.T3;
        var s = Settings.Current;
        var kept = (t3.Link, T3Usage.FolderOf, s.T3Pick, s.T3Project, s.T3Link, s.AiViaT3, s.UsageFromT3, s.UiStyle);
        string usage = Path.Combine(dir, "usage");
        Directory.CreateDirectory(usage);
        foreach (var (id, driver, used) in new[] { ("claudeAgent", "claudeAgent", 47), ("claudeWork", "claudeAgent", 9), ("codex", "codex", 21) })
            await File.WriteAllTextAsync(Path.Combine(usage, id + ".json"), PickersUsage(id, driver, used));
        var projects = new List<T3Project>
        {
            new("p1", "shop-web", @"C:\Example\Apps\shop-web", "claudeAgent", "claude-opus-5-5", null),
            new("p2", "docs", @"C:\Example\Apps\docs", null, null, null),
            new("p3", "portfolio", @"C:\Example\Sites\portfolio", null, null, null),
            new("p4", "server-tools", @"C:\Example\Apps\server-tools", null, null, null),
            new("p5", "landing-2026", @"C:\Example\Sites\landing-2026", null, null, null),
        };
        T3Row Row(string id, string project, string ko, string en, string status, double minutesAgo, int pending = 0) =>
            new(id, project, Tr(ko, en), status, "claudeAgent", "claude-opus-5-5", DateTime.UtcNow.AddMinutes(-minutesAgo), false, pending);
        var rows = new List<T3Row>
        {
            Row("qa-a1", "p1", "결제 화면 테스트 보강", "Shore up the checkout tests", "idle", 1),
            Row("qa-a2", "p1", "로그인 범위 정하기", "Scope the login rework", "waiting", 6, pending: 1),
            Row("qa-b1", "p2", "README 번역 점검", "Check the README translation", "idle", 30),
        };
        ChatWindow? cw = null;
        try
        {
            t3.Link = new PickersT3();
            T3Usage.FolderOf = () => usage;
            (s.T3Link, s.AiViaT3, s.UsageFromT3, s.T3Project, s.T3Pick) = (true, true, true, "p1", null);
            void Reset() => t3.SetForQa(rows, projects, T3Wire.Catalog(JsonNode.Parse(PickersCatalog)!));
            Reset();

            ChatThread New(string model, string options)
            {
                var t = host.Chats.New();
                t.Model = model;
                t.T3ProjectKey = "p1";
                t.T3Options = T3Wire.Options(JsonNode.Parse(options));
                return t;
            }
            var asked = New("t3:claudeAgent/claude-opus-5-5", """{"effort":"xhigh","ultracode":true}""");
            var started = t3.ChatForQa(rows[0], new[]
            {
                new T3Item(0, "u1", "user_message", "completed", Tr("결제 화면 테스트를 실패 경로 위주로 보강해 주세요.", "Shore up the checkout tests, mostly the failure paths."), null, false),
                new T3Item(1, "w1", "assistant_message", "completed", Tr("기존 테스트는 성공 경로만 보고 있었습니다. 카드 거절, 시간 초과, 중복 결제 세 가지를 추가했습니다.\n\n| 파일 | 추가 |\n|---|---|\n| checkout.test.ts | 6 |\n| payment.test.ts | 3 |", "The tests only covered the happy path. I added a declined card, a timeout and a double charge.\n\n| File | Added |\n|---|---|\n| checkout.test.ts | 6 |\n| payment.test.ts | 3 |"), null, false),
            });
            var own = new ChatThread { Id = "qa-own", Title = Tr("로그 분석", "Log analysis"), Model = "sonnet" };
            own.Messages.Add(new ChatMessage { Role = "user", Text = Tr("첨부한 로그에서 느려진 구간을 찾아 주세요", "Find where the attached log slows down") });
            own.Messages.Add(new ChatMessage { Role = "assistant", Text = Tr("14시 20분부터 요청이 밀렸습니다.\n\n- 평균 120 ms에서 840 ms로 늘었습니다\n- 같은 시각에 디스크 대기도 함께 올라갔습니다", "Requests began to pile up at 14:20.\n\n- From 120 ms on average to 840 ms\n- Disk waits rose with them") });

            cw = new ChatWindow(host, started) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false, Width = PickersWidth, Height = PickersHeight };
            cw.Show();
            var window = cw;

            Task Quick(PickerKind kind, string name) => After(() => w.CapturePickerForQa(kind, Named(name)));
            Task Window(PickerKind kind, string name, bool favorites = false) => After(() => window.CapturePickerForQa(kind, Named(name), favorites));
            string Named(string name) => Path.Combine(dir, $"{l}-{name}.png");
            async Task After(Func<Task> draw)
            {
                await Task.Delay(350);
                await window.Dispatcher.InvokeAsync(draw, System.Windows.Threading.DispatcherPriority.ApplicationIdle).Task.Unwrap();
            }

            foreach (var (style, theme) in DrawnLooks)
            {
                SettingEffects.UiStyle(style);
                Theme.Apply(theme);
                string look = (style == UiStyle.DefaultKey ? "" : style + "-") + theme;
                s.AiViaT3 = true;
                w.ShowChat(asked);
                await Snap(w, dir, $"{l}-{look}-q1-closed");
                await Quick(PickerKind.Folder, $"{look}-q2-folder");
                await Quick(PickerKind.Model, $"{look}-q3-model");
                cw.Open(asked);
                await After(() => { window.Capture(Named($"{look}-w1-new")); return Task.CompletedTask; });
                await Window(PickerKind.Folder, $"{look}-w2-folder");
                await Window(PickerKind.Model, $"{look}-w3-model");
                cw.Open(started);
                await After(() => { window.Capture(Named($"{look}-w4-started")); return Task.CompletedTask; });
                await Window(PickerKind.Model, $"{look}-w5-started-model", favorites: true);
                s.AiViaT3 = false;
                cw.Open(own);
                await Window(PickerKind.Model, $"{look}-w6-own-model");
                w.ShowChat(own);
                await Quick(PickerKind.Model, $"{look}-q4-own-model");
                await cw.HandoffForQa(true);
                await After(() => { window.Capture(Named($"{look}-h1-panel")); return Task.CompletedTask; });
                await Window(PickerKind.Folder, $"{look}-h2-folder");
                await Window(PickerKind.Model, $"{look}-h3-model");
                await cw.HandoffForQa(false);
                Reset();
            }
            SettingEffects.UiStyle(UiStyle.DefaultKey);
            Theme.Apply("dark");
            s.AiViaT3 = true;
            cw.Width = cw.MinWidth;
            cw.Height = cw.MinHeight;
            cw.Open(started);
            await Window(PickerKind.Model, "dark-w7-small");
        }
        finally
        {
            cw?.Close();
            (t3.Link, T3Usage.FolderOf, s.T3Pick, s.T3Project, s.T3Link, s.AiViaT3, s.UsageFromT3, s.UiStyle) = kept;
            t3.SetForQa(new List<T3Row>(), new List<T3Project>());
        }
    }
}
