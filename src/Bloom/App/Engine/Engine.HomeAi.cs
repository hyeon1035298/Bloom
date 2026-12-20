using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// Two opt-in home blocks. Neither one starts a watcher or keeps a second history.
internal sealed partial class Engine
{
    private ResultItem HomeSetting(string page, string title, string note) => new()
    {
        Id = "home:setting:" + page,
        Kind = ItemKind.Setting,
        Icon = IconSpec.Of(G.Settings),
        Title = title,
        Subtitle = note,
        PrimaryLabel = Tr("설정 열기", "Open Settings"),
        Run = () => host.OpenSettings(page),
    };

    private Section WorkBlock(int count)
    {
        var block = new Section(Home.Name("aiwork"));
        if (!Settings.Current.Notices)
        {
            block.Items.Add(HomeSetting("notices", Tr("작업 알림", "Task Notifications"),
                Tr("작업 알림을 켜면 진행 중인 작업이 표시됩니다", "Turn on Task Notifications to see active tasks")));
            return block;
        }
        ListWork(block, Notices.HomeTurns, NoticeLog.Waiting, count, OpenWork);
        if (block.Items.Count == 0)
            block.Items.Add(new ResultItem
            {
                Id = "aiwork:inbox",
                Kind = ItemKind.Command,
                Icon = IconSpec.Of(G.Bell),
                Title = Tr("진행 중인 작업이 없습니다", "No active tasks"),
                Subtitle = Tr("알림 센터", "Notification Center"),
                StayOpen = true,
                Run = () => host.Window.Go(Mode.Inbox),
            });
        return block;
    }

    // A waiting card appears once. Keep its action but not the tool arguments or answer options on Home.
    internal static void ListWork(Section block, IEnumerable<AgentTask> active, IReadOnlyList<NoticeEntry> asks, int count, Action<AgentTask> open)
    {
        foreach (var ask in asks.Take(count))
        {
            var item = FromWaiting(ask);
            item.Subtitle = ask.Head;
            block.Items.Add(item);
        }
        var turns = active.Where(t => !asks.Any(a => a.Key == t.Key)).OrderByDescending(t => t.Waiting).ThenByDescending(t => t.Since).ToList();
        int waiting = asks.Count + turns.Count(t => t.Waiting);
        if (waiting > 0) block.Note = Tr($"대기 {waiting}건", $"{waiting} waiting");
        foreach (var t in turns.Take(count - block.Items.Count))
        {
            var state = t.Waiting ? Tr("승인 대기", "Awaiting approval") : Tr("진행 중", "In progress");
            block.Items.Add(new ResultItem
            {
                Id = "aiwork:" + t.Key,
                Kind = ItemKind.Command,
                Title = t.Title,
                Subtitle = t.Tool + " · " + state,
                Accessory = Ago(t.Since.ToLocalTime()),
                Icon = IconSpec.Of(t.Waiting ? G.Clock : G.Sparkle, t.Waiting),
                PrimaryLabel = Tr("세션으로 이동", "Go to session"),
                StayOpen = true,
                Run = () => open(t),
            });
        }
    }

    private void OpenWork(AgentTask turn)
    {
        // The work may have finished while the launcher was open. Never jump to a recycled process.
        if (Notices.CurrentWindow(turn) is not { } open)
        {
            host.Window.ShowToast(Tr("이 작업의 창을 찾을 수 없습니다", "Could not find the window for this task"));
            return;
        }
        host.Window.Dismiss();
        open();
    }

    private Section ProjectBlock(HomeWidget w)
    {
        var t3 = host.Chats.T3;
        var block = new Section(Home.Name(w.Key));
        if (w.Collapsed) return block;
        bool demo = host.Opt.Demo || host.Opt.CaptureDir is not null;
        if (!Settings.Current.T3Link || !demo && !t3.Present)
        {
            block.Items.Add(HomeSetting("ai", Tr("T3 Code 연결", "T3 Code Connection"), T3Session.UnreachedNote));
            return block;
        }
        if (!demo)
        {
            block.Reload = () => _ = t3.LoadHome(refresh: true);
            _ = t3.LoadHome();
        }
        if (t3.HomeLoading) block.Note = Tr("불러오는 중…", "Loading…");
        if (t3.HomeUnavailable || t3.HomeLoading && t3.Projects.Count == 0)
        {
            block.Items.Add(new ResultItem
            {
                Id = "t3projects:status",
                Kind = t3.HomeLoading ? ItemKind.Info : ItemKind.Command,
                Icon = IconSpec.Of(t3.HomeLoading ? G.Folder : G.Warning),
                Title = t3.HomeLoading ? Tr("T3의 폴더를 읽는 중…", "Loading folders from T3…") :
                    Tr("T3에 닿지 못했어요. T3 Code가 켜져 있는지 보세요.", "Could not connect to T3. Make sure T3 Code is running."),
                StayOpen = true,
                PrimaryLabel = Tr("다시 시도", "Retry"),
                Run = t3.HomeLoading ? null : block.Reload,
            });
            return block;
        }

        void Review()
        {
            host.Window.ShowToast(Tr("프로젝트 목록을 다시 확인하세요", "Check the project list again"));
            block.Reload?.Invoke();
        }

        ResultItem Project(T3Project? p) => new()
        {
            Id = "t3project:" + (p?.Id ?? T3Chats.ScratchKey),
            Kind = ItemKind.Ai,
            Title = p?.Title ?? Tr("폴더 없이", "No folder"),
            Subtitle = p?.Root,
            Accessory = Tr("새 대화", "New chat"),
            Icon = IconSpec.Of(p is null ? G.Add : G.Folder),
            PrimaryLabel = Tr("새 T3 스레드", "New T3 Thread"),
            StayOpen = true,
            Run = () =>
            {
                if (t3.HomeDraft(p?.Id) is { } chat) host.OpenChatWindow(chat);
                else Review();
            },
        };

        foreach (var project in t3.ProjectOrder().ThenByDescending(p => t3.LastIn(p.Id)?.Updated).Take(Home.Count(w)))
        {
            var item = Project(project);
            block.Items.Add(item);
            if (t3.LastIn(project.Id) is not { } row) continue;
            var resume = new ActionItem
            {
                Title = Tr("최근 대화 이어가기", "Continue recent chat") + (row.Title.Length > 0 ? " · " + row.Title : ""),
                SideLabel = Tr("이어가기", "Continue"),
                Keys = "Ctrl+Enter",
                Glyph = G.Chat,
                StayOpen = true,
                Run = () =>
                {
                    if (t3.Resume(row, host.Chats.Threads) is { } chat) host.OpenChatWindow(chat);
                    else Review();
                },
            };
            item.Side = resume;
            item.MoreActions = () => [resume, new ActionItem
            {
                Title = Tr("최근 대화를 T3에서 열기", "Open recent chat in T3"),
                Glyph = G.NewWindow,
                StayOpen = true,
                Run = () =>
                {
                    if (t3.ResumeRow(row) is null) Review();
                    else if (!T3Threads.OpenThread(row.Id)) host.Window.ShowToast(Tr("T3를 열지 못했어요", "Could not open T3"));
                },
            }];
        }
        if (block.Items.Count == 0) block.Items.Add(Project(null));
        return block;
    }
}
