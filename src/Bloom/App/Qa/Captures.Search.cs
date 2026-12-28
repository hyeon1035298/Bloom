using System;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using Bloom.Clip;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set search`: a typed search beside its preview, one picture per kind of result, an app with windows open
/// (Captures.SearchApps.cs), then a launcher too narrow for both. What each preview takes to be made goes to search.txt, in
/// ms (the first one, then again).
internal static partial class Captures
{
    /// A picture's name, the line typed, and the row chosen: the first one whose id starts so ("" the first of all).
    private static readonly (string name, string text, string id)[] Searches =
    [
        ("command-notes", Tr("메모", "Notes"), ""),
        ("command-clipboard", Tr("클립보드", "Clipboard"), "cmd:clipboard"),
        ("command-timer", Tr("타이머", "Timer"), "cmd:timer"),
        ("command-windows", Tr("창 전환", "Window Switcher"), "cmd:windows"),
        ("command-record", Tr("화면 녹화", "Screen Recording"), "cmd:record"),
        ("app", Tr("파일 탐색기", "File Explorer"), ""),
        ("store-app", Tr("계산기", "Calculator"), "uwp:"),
        ("bloom-setting", Tr("유리", "Glass"), "cfg:"),
        ("bloom-setting-data", Tr("메모", "Notes"), "cfg:data:"),
        ("windows-setting", Tr("디스플레이", "Display"), "set:"),
        ("sum", "1280*3/4", "calc"),
        ("units", "10 km to mi", "calc"),
        ("date", Tr("크리스마스까지", "days until christmas"), "date"),
        ("color", "#d1495b", "color"),
        ("ask", Tr("이번 주말에 비가 오면 어디로 가면 좋을까요", "Where can we go this weekend if it rains"), "ai:ask"),
        ("ask-new", Tr("이번 주말에 비가 오면 어디로 가면 좋을까요", "Where can we go this weekend if it rains"), "ai:ask-new"),
        ("web", Tr("비 오는 날 전시", "exhibitions on a rainy day"), "web:search"),
        ("link", "example.com", "url:"),
        ("toggle", Tr("다크 모드", "Dark Mode"), "sys:"),
        ("file", @"C:\Windows\explorer.exe", ""),
        ("folder", @"C:\Windows\Web", ""),
        ("command-restart", Tr("다시 시작", "Restart"), "cmd:restart"),
        ("site", "yt " + Tr("고양이", "cats"), "ql:"),
    ];

    private static async Task SearchScreens(Host host, Launcher w, string dir)
    {
        var log = new StringBuilder();
        long now = DateTimeOffset.Now.ToUnixTimeMilliseconds();
        string[] copied = [Tr("서울시 중구 세종대로 110", "110 Main Street"), "https://example.com/meeting", Tr("견적서 다시 보내기", "Send the quote again")];
        for (int i = 0; i < copied.Length; i++)
            host.Clipboard.Add(new ClipEntry { Id = "clip:qa-search-" + i, Kind = "text", Text = copied[i], Copied = now - i * 60_000, Source = Tr("메모장", "Notepad") });
        Timers.Add("timer", Tr("집중", "Focus"), DateTime.Now.AddMinutes(25));
        string theme = Theme.P.Dark ? "dark" : "light", look = UiStyle.Key;
        var settings = new TaskCompletionSource(); // Windows' own list of them, which the demo leaves out
        WindowsSettings.Load(() => settings.TrySetResult());
        await Task.WhenAny(settings.Task, Task.Delay(8000));
        foreach (var (name, text, id) in Searches)
        {
            w.Go(Mode.Root, text);
            if (Path.IsPathRooted(text)) await Task.Delay(800); // looked for on the disk, then read for its preview
            for (int i = 0; i < 40 && w.Selected?.Id.StartsWith(id, StringComparison.Ordinal) != true; i++) w.MoveForQa(1);
            log.AppendLine($"{name}: {w.Selected?.Id} · {w.PreviewCostForQa():0.0} then {w.PreviewCostForQa():0.0}");
            await Snap(w, dir, $"{look}-{theme}-{name}");
        }
        await SearchAppScreens(host, w, dir, $"{look}-{theme}");
        await MenuScreens(w, dir, $"{look}-{theme}");
        const double narrow = 760; // no room for the preview (Launcher.ResultsSplitFrom)
        double was = w.Width;
        w.Width = narrow * Theme.Scale;
        await Shot(w, dir, $"{look}-{theme}-narrow", Mode.Root, Tr("메모", "Notes"));
        await Shot(w, dir, $"{look}-{theme}-narrow-sum", Mode.Root, "1280*3/4");
        w.Width = was;
        await Snap(w, dir, $"{look}-{theme}-wide-again");
        File.WriteAllText(Path.Combine(dir, "search.txt"), log.ToString());
    }

    /// What can be done to a file and to one's own command, then the two questions: one with a loss, one without.
    private static async Task MenuScreens(Launcher w, string dir, string name)
    {
        var script = UserCommands.New("script", Tr("사진 백업", "Back up photos"), "Get-Date", "bk");
        script.ShowWindow = true;
        UserCommands.Upsert(script);
        foreach (var (what, text) in new[] { ("file", @"C:\Windows\explorer.exe"), ("command", "bk") })
        {
            w.Go(Mode.Root, text);
            await Task.Delay(800); // the rows have their places, which the menu opens on
            w.OpenActions();
            await Snap(w, dir, $"{name}-menu-{what}");
            w.CloseActionsForQa();
        }
        UserCommands.Remove(script);
        string file = Tr("견적 비교표", "Quote comparison") + ".xlsx", app = Tr("메모장", "Notepad");
        w.Confirm(Tr($"‘{file}’ 항목을 휴지통으로 옮깁니다", $"Move ‘{file}’ to the Recycle Bin?"), Tr("휴지통에서 복원할 수 있습니다.", "You can restore it from the Recycle Bin."),
            new ActionItem { Title = Tr("휴지통으로", "Move to bin"), Danger = true, StayOpen = true });
        await Snap(w, dir, $"{name}-question");
        w.Confirm(Tr($"‘{app}’ 앱을 설치합니다", $"Install ‘{app}’?"), Tr("설치하면 패키지 사용 조건에 동의하게 됩니다.", "Installing accepts the package license terms."),
            new ActionItem { Title = Tr("설치", "Install"), StayOpen = true });
        await Snap(w, dir, $"{name}-question-safe");
        w.CloseActionsForQa();
    }
}
