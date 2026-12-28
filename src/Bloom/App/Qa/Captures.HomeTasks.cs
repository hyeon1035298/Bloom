using System;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Music;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set hometasks`: made-up jobs, notes, projects, numbers and a song on the home of the settings as it stands there,
    /// then on the finished home 할 일 먼저 as pressed over it, in the style and the theme of the settings: with a job that
    /// waits and with none, in 홈 편집, in the other theme, and in two columns and one.
    private static Task HomeTaskScreens(Host host, Launcher w, string dir) =>
        OnMadeUpHome(host, w, dir, "hometasks", TaskScreens(host, w, dir, HomeState.Now()));

    private static Func<Func<string, Task>, Action<string, bool>, Task> TaskScreens(Host host, Launcher w, string dir, HomeState own) => async (take, _) =>
    {
        var tasks = Array.Find(FinishedHome.All, h => h.Id == "tasks")!.Of(own);
        var turns = SampleTasks(host, w);
        own.PutBack();
        Notices.TurnsForQa(turns);
        w.Go(Mode.Root, "");
        w.Refresh(true);
        await take("own");
        tasks.PutBack();
        await take("home");
        Notices.TurnsForQa(turns[1..]);
        await take("none-waiting");
        Notices.TurnsForQa();
        await take("no-jobs");
        Notices.TurnsForQa(turns);
        w.ToggleHomeEdit();
        await Task.Delay(300);
        await Snap(w, dir, "edit");
        w.ToggleHomeEdit();
        string theme = Settings.Current.Theme == "light" ? "dark" : "light";
        Theme.Apply(theme);
        await take("home-" + theme);
        Theme.Apply(Settings.Current.Theme);
        foreach (int wide in new[] { 900, 640 })
        {
            w.Width = wide;
            await take("home-" + wide);
        }
        // two that wait, the first of them chosen: over two columns, then in one
        w.Width = Settings.Current.Width;
        Notices.TurnsForQa(turns[0], turns[1] with { Waiting = true }, turns[2]);
        foreach (int span in new[] { 2, 1 })
        {
            Settings.Current.HomeRoom = 0;
            Home.SetSpan("aiwork", span);
            await take("waiting-" + span);
            w.SelectRow("aiwork:qa-1");
            await Snap(w, dir, "waiting-chosen-" + span);
        }
        // the icons in 홈 편집: one of the two rows chosen, then the other folded, which leaves each a strip of its own
        tasks.PutBack();
        Notices.TurnsForQa(turns);
        w.ToggleHomeEdit();
        w.ChooseForQa(Home.MostUsedKey, part: true);
        await Task.Delay(300);
        await Snap(w, dir, "edit-icons");
        Home.SetCollapsed(Home.FavoritesKey, true);
        w.Refresh(true);
        w.ChooseForQa(Home.MostUsedKey);
        await Task.Delay(300);
        await Snap(w, dir, "edit-icons-folded");
        w.ToggleHomeEdit();
        Notices.TurnsForQa();
    };

    private static AgentTask[] SampleTasks(Host host, Launcher w)
    {
        var now = DateTime.UtcNow;
        Settings.Current.Notices = true;
        (w.Width, w.Height) = (Settings.Current.Width, Settings.Current.Height);
        OtherApps.SetForQa(new MediaNow("Spotify.exe", Tr("새벽 산책", "Morning Walk"), Tr("데모 테이프", "Demo Tape"), MediaStatus.Playing,
            TimeSpan.FromSeconds(74), TimeSpan.FromSeconds(212), true, true, true, false));
        (string Title, TimeSpan Ago)[] notes =
        [
            (Tr("장보기", "Groceries"), TimeSpan.Zero), (Tr("회의에서 정할 것", "To settle at the meeting"), TimeSpan.FromHours(3)), (Tr("읽을 책", "Books to read"), TimeSpan.FromHours(6)),
            (Tr("이사 준비", "Moving plan"), TimeSpan.FromDays(1)), (Tr("포스터에 넣을 문구", "Words for the poster"), TimeSpan.FromDays(2)),
        ];
        foreach (var (title, ago) in notes)
            Notes.New(title).Updated = DateTimeOffset.Now.Subtract(ago).ToUnixTimeMilliseconds();
        (string Project, string Chat, TimeSpan Ago)[] projects =
        [
            (Tr("쇼핑몰 앱", "Shop app"), Tr("결제 화면 검수", "Checkout review"), TimeSpan.FromMinutes(3)), (Tr("홈페이지", "Website"), Tr("번역 확인", "Check the translation"), TimeSpan.FromMinutes(12)),
            (Tr("사진 정리", "Photo sorter"), Tr("캡처 창 다듬기", "Polish the capture window"), TimeSpan.FromDays(1)), (Tr("포트폴리오", "Portfolio"), Tr("첫 화면 글자", "Type on the first page"), TimeSpan.FromDays(4)),
            (Tr("가계부", "Budget"), Tr("설정 창", "The settings window"), TimeSpan.FromDays(7)),
        ];
        host.Chats.T3.SetForQa(
            [.. projects.Select((p, i) => new T3Row($"qa-t{i}", $"qa-p{i}", p.Chat, "idle", i == 1 ? "codex" : "claudeAgent", i == 1 ? "gpt-6" : "claude-opus-5-5", now - p.Ago, false, 0))],
            [.. projects.Select((p, i) => new T3Project($"qa-p{i}", p.Project, null, null, null, null))]);
        AgentTask[] turns =
        [
            new("qa-1", "Claude Code", Tr("로그인 화면 고치기", "Fix the sign-in screen"), null, true, now.AddMinutes(-3)),
            new("qa-2", "Codex", Tr("번역 확인", "Check the translation"), null, false, now.AddMinutes(-12)),
            new("qa-3", "Claude Code", Tr("테스트 다시 돌리기", "Run the tests again"), null, false, now.AddMinutes(-41)),
        ];
        foreach (var app in host.Apps.Apps.Take(6))
            for (int i = 0; i < 3; i++) Usage.Touch(app.Id);
        return turns;
    }
}
