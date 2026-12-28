using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The session's programs by memory or CPU. Enter lets the app close its windows and ask to save.
internal sealed partial class Engine
{
    public bool ProcByMemory = true; // memory keeps the rows still; CPU reorders every sample

    public List<Section> ProcessesView(string text)
    {
        var p = host.Processes;
        var q = new Query(text);
        var groups = p.Groups;
        var list = groups.Where(g => q.IsEmpty || Matcher.Score(q, g.Match) > 0);
        list = ProcByMemory || !p.Measured ? list.OrderByDescending(g => g.Memory) : list.OrderByDescending(g => Math.Round(g.Cpu, 1)).ThenByDescending(g => g.Memory);
        var items = list.ToList();
        var s = new Section(Tr("실행 중인 앱", "Running apps"))
        {
            Choice = () => Ui.ProcessColumns.Head(ProcByMemory, SortProcesses),
        };
        foreach (var g in items) s.Items.Add(FromProc(g));
        if (items.Count == 0)
            s.Empty = groups.Count == 0 && !p.Measured
                ? new(G.App, Tr("앱 목록을 불러오는 중", "Reading apps"), Working: true)
                : new(G.App, q.IsEmpty ? Tr("검색된 앱 없음", "No matching apps") : Tr($"‘{text.Trim()}’ 앱이 없습니다", $"No running apps match ‘{text.Trim()}’"),
                    Tr($"실행 중인 앱 {groups.Count}개에서 찾았습니다.", $"Searched {groups.Count} running apps."));
        return new List<Section> { s };
    }

    private void SortProcesses(bool memory)
    {
        if (ProcByMemory == memory) return;
        ProcByMemory = memory;
        host.Window.Refresh(false);
    }

    internal ResultItem FromProc(ProcGroup g)
    {
        int n = g.Pids.Count;
        bool locked = g.Protected || g.Self;
        var item = new ResultItem
        {
            Id = "proc:" + g.Key.ToLowerInvariant(),
            Kind = ItemKind.Process,
            Title = g.Name,
            Subtitle = g.Self ? Tr("Bloom, 현재 앱", "Bloom, current app") : g.Protected ? Tr($"{g.Exe}, Windows에 필요해서 끌 수 없습니다", $"{g.Exe}, required by Windows and cannot be closed") : Join(g.Exe, n > 1 ? Tr($"프로세스 {n}개", $"{n} processes") : null),
            Icon = g.Path is { } path ? IconSpec.Shell(path) : IconSpec.Of(G.App),
            Data = (Func<ResultItem, Ui.Row>)(row => Ui.ProcessColumns.Line(row, g.Cpu < 0 ? "…" : $"{g.Cpu:0.0}%", Size(g.Memory))),
            PrimaryLabel = locked ? "" : Tr("종료", "Quit"),
            StayOpen = true,
        };
        if (locked) return item;
        string what = Tr($"‘{g.Name}’{(n > 1 ? $" 프로세스 {n}개" : "")}", $"‘{g.Name}’{(n > 1 ? $" ({n} processes)" : "")}");
        item.Run = () => host.EndProcess(g, false);
        void AskForce() => host.Window.Confirm(Tr($"{what} 앱을 강제 종료합니다", $"Force quit {what}?"),
            Tr("저장하지 않은 내용은 사라집니다.", "Unsaved changes will be lost."), new ActionItem
            {
                Title = Tr("강제 종료", "Force Quit"),
                Glyph = G.Close,
                Danger = true,
                StayOpen = true,
                Run = () => host.EndProcess(g, true),
            });
        item.MoreActions = () =>
        {
            var list = new List<ActionItem>
            {
                new() { Title = Tr("강제 종료", "Force Quit"), Keys = "Ctrl+Shift+Enter", Glyph = G.Close, Danger = true, StayOpen = true, Run = AskForce },
            };
            if (g.Exe.Equals("explorer.exe", StringComparison.OrdinalIgnoreCase))
                list.Insert(0, new ActionItem { Title = Tr("탐색기 다시 시작", "Restart File Explorer"), Glyph = G.Restart, StayOpen = true, Run = () => host.RestartExplorer(g) });
            else if (AppRestart.Shortcut(g, Apps.Apps) is { } app)
                list.Insert(0, RestartAction(app, group: g));
            if (g.Path is { } p) list.Add(new ActionItem { Title = Tr("파일 위치 열기", "Open file location"), Glyph = G.Folder, Run = () => Launch.Reveal(p) });
            list.Add(new ActionItem
            {
                Title = ProcByMemory ? Tr("CPU 순으로 보기", "Sort by CPU") : Tr("메모리 순으로 보기", "Sort by memory"),
                Keys = "Ctrl+S",
                Glyph = G.Refresh,
                StayOpen = true,
                Run = () => SortProcesses(!ProcByMemory),
            });
            return list;
        };
        return item;
    }

    private readonly HashSet<string> restarting = new(StringComparer.OrdinalIgnoreCase);

    private ActionItem RestartAction(AppEntry app, List<OpenWindow>? windows = null, ProcGroup? group = null) => new()
    {
        Title = Tr("다시 시작", "Restart"),
        Glyph = G.Restart,
        Run = async () =>
        {
            if (!restarting.Add(app.Path)) return;
            try
            {
                var apps = Apps.Apps;
                var end = await System.Threading.Tasks.Task.Run(() => AppRestart.Run(app, apps, windows, group));
                if (end == AppRestart.End.Started) Usage.Touch(app.Id);
                else
                {
                    bool failed = end == AppRestart.End.Failed;
                    Notices.Result(failed ? false : null, app.Name, $"{Tr("다시 시작", "Restart")} {(failed ? Tr("실패", "Failed") : Tr("취소됨", "Cancelled"))}",
                        end == AppRestart.End.Prompt ? Tr("응답 대기 중", "Waiting for a reply") : null);
                }
            }
            finally { restarting.Remove(app.Path); }
        },
    };
}
