using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.App;

/// 창 전환: the open windows, front to back, and the few that match in the root search.
internal sealed partial class Engine
{
    public List<Section> WindowsView(string text)
    {
        var q = new Query(text);
        var all = OpenWindows.List();
        var list = WindowMatches(all, q, host.Clipboard?.LastForeground ?? IntPtr.Zero);
        var s = new Section(Tr("열린 창", "Open Windows"), Tr($"{list.Count}개", $"{list.Count}"));
        foreach (var w in list) s.Items.Add(FromWindow(w));
        if (s.Items.Count == 0)
            s.Empty = new(G.NewWindow, q.IsEmpty ? Tr("검색된 창 없음", "No matching windows") : Tr($"‘{text.Trim()}’ 창이 없습니다", $"No windows match ‘{text.Trim()}’"),
                Tr($"열린 창 {all.Count}개에서 찾았습니다.", $"Searched {all.Count} open windows."),
                Steps: [new() { Title = Tr("앱에서 찾기", "Search apps"), StayOpen = true, Run = () => host.OpenView(Mode.Root, text) }]);
        return new List<Section> { s };
    }

    /// The previous foreground window comes before even a topmost one. For a line of several words each may name
    /// either the title or the program, in either keyboard layout. A whole-line match breaks ties first.
    internal static List<OpenWindow> WindowMatches(List<OpenWindow> all, Query q, IntPtr before)
    {
        if (q.IsEmpty)
        {
            int at = all.FindIndex(w => w.Handle == before && !w.OtherDesktop);
            if (at <= 0) return all;
            var front = new List<OpenWindow>(all);
            front.RemoveAt(at);
            front.Insert(0, all[at]);
            return front;
        }

        var words = q.Raw.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(word => (Typed: word == q.Raw ? q : new Query(word), Other: FileWords.Other(word) is { } other ? new Query(other) : null)).ToArray();
        return all.Select(w => (Window: w, Score: Rank(w.Match))).Where(hit => hit.Score > 0)
            .OrderBy(hit => hit.Window.OtherDesktop).ThenByDescending(hit => hit.Window.Handle == before)
            .ThenByDescending(hit => hit.Score).Select(hit => hit.Window).ToList();

        int Rank(MatchTarget target)
        {
            const int least = 560;
            int whole = Matcher.Score(q, target);
            if (whole >= least) return whole;
            foreach (var (typed, other) in words)
            {
                int score = words.Length == 1 ? whole : Matcher.Score(typed, target);
                if (score < least && other is not null) score = Matcher.Score(other, target);
                if (score < least) return 0;
            }
            return least - 1;
        }
    }

    /// The root search: windows whose title or app matches well (at most 3), where 검색 결과 순서 puts them.
    private Section? RootWindows(Query q, bool lookup)
    {
        if (!Settings.Current.WindowsInRoot || q.Lower.Length < 2) return null;
        // A saved line may run without anyone choosing a window on another desktop.
        var all = OpenWindows.List();
        var found = Score(lookup ? all.TakeWhile(w => !w.OtherDesktop) : all, w => w.Match, q)
            .OrderBy(w => w.OtherDesktop).Take(3).ToList();
        if (found.Count == 0) return null;
        var s = new Section(Tr("열린 창", "Open Windows")) { OrderKey = ResultOrder.Windows };
        foreach (var w in found) s.Items.Add(FromWindow(w));
        return s;
    }

    public ResultItem FromWindow(OpenWindow w)
    {
        IntPtr h = w.Handle;
        var item = new ResultItem
        {
            Id = "win:" + h.ToInt64(),
            Kind = ItemKind.Window,
            Title = w.Title,
            Subtitle = w.App == w.Title ? null : w.App,
            Accessory = w.OtherDesktop ? OtherDesktop : w.Minimized ? Tr("최소화됨", "Minimized") : Tr("창", "Window"),
            Icon = w.Exe is not null ? IconSpec.Shell(w.Exe) : IconSpec.Of(G.NewWindow),
            Data = w,
            PrimaryLabel = Tr("전환", "Switch"),
            Run = () => GoTo(h),
        };
        item.MoreActions = () =>
        {
            var list = new List<ActionItem>
            {
                new() { Title = Tr("창 닫기", "Close window"), Keys = "Ctrl+W", Glyph = G.Close, StayOpen = true, Run = () => CloseWindow(h, w.Title) },
            };
            if (Features.On("layout")) list.Add(TopAction(h));
            if (!w.OtherDesktop)
            {
                list.Add(new() { Title = Tr("최소화", "Minimize"), Glyph = G.Down, StayOpen = true, Run = () => MinimizeWindow(h) });
                list.Add(new() { Title = Tr("최대화해서 전환", "Maximize and switch"), Glyph = G.Up, Run = () => Told(OpenWindows.Maximize(h)) });
                if (Features.On("layout")) list.AddRange(LayoutActions(h));
            }
            if (w.Exe is { } exe)
            {
                list.Add(new ActionItem { Title = Tr("파일 위치 열기", "Open file location"), Keys = "Ctrl+Enter", Glyph = G.Folder, Run = () => Launch.Reveal(exe) });
                list.Add(new ActionItem { Title = Tr("제목 복사", "Copy title"), Keys = "Ctrl+Shift+C", Glyph = G.Copy, Run = () => Launch.Copy(w.Title) });
            }
            return list;
        };
        return item;
    }

    private static string WindowRefused => Tr("관리자 권한으로 실행한 창은 Bloom에서 바꿀 수 없습니다", "Windows does not let Bloom change a window run as administrator");

    private static string OtherDesktop => Tr("다른 데스크톱", "Other desktops");

    /// To the front with a window, once the launcher is gone; a refusal is told on a card.
    internal static WindowAnswer GoTo(IntPtr h)
    {
        var answer = OpenWindows.Switch(h);
        if (answer == WindowAnswer.OtherDesktop) FollowWindow(h);
        return Told(answer);
    }

    /// Windows may decline foreground activation, and the public desktop manager has no switch command. Never move
    /// the window, force input or launch a second copy. Give the shell time to show it before pointing to Task View.
    private static async void FollowWindow(IntPtr h)
    {
        const int settleMs = 600;
        Win32.SetForegroundWindow(h);
        await Task.Delay(settleMs);
        OpenWindows.Invalidate();
        if (!OpenWindows.Alive(h)) return;
        if (Win32.Cloaked(h) || Win32.GetForegroundWindow() != h)
            Notices.Result(false, Tr("창 전환", "Window Switcher"), $"{OtherDesktop} (Win+Tab)", null);
        else if (Win32.IsIconic(h)) Win32.ShowWindow(h, Win32.SW_RESTORE, wait: false);
    }

    private static WindowAnswer Told(WindowAnswer answer)
    {
        if (answer == WindowAnswer.Refused) Notices.Result(false, Tr("창 전환", "Window Switcher"), WindowRefused, null);
        return answer;
    }

    private void MinimizeWindow(IntPtr h)
    {
        if (OpenWindows.Minimize(h) == WindowAnswer.Refused) host.Window.ShowToast(WindowRefused);
        else
        {
            OpenWindows.Invalidate();
            host.Window.Refresh(true);
        }
    }

    private void CloseWindow(IntPtr h, string title)
    {
        if (OpenWindows.Close(h) == WindowAnswer.Refused)
        {
            host.Window.ShowToast(WindowRefused);
            return;
        }
        host.Window.ShowToast(Tr($"‘{Clip(title, 24)}’ 창 닫기 요청 완료", $"Requested to close ‘{Clip(title, 24)}’"));
        // the app may ask to save first; the list catches up a moment later
        _ = Task.Delay(500).ContinueWith(_ => host.Window.Dispatcher.BeginInvoke(() =>
        {
            OpenWindows.Invalidate();
            if (host.Window.IsShowing && host.Window.Mode is Mode.Windows or Mode.Root) host.Window.Refresh(true);
        }), TaskScheduler.Default);
    }
}
