using System;
using System.Collections.Generic;
using System.Linq;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// Two opt-in home blocks. Neither one starts a watcher or keeps a second history.
internal sealed partial class Engine
{
    /// `block`: whose line it is, as two blocks may lead to the same page.
    private ResultItem HomeSetting(string block, string page, string title, string note) => new()
    {
        Id = $"home:setting:{block}:{page}",
        Kind = ItemKind.Setting,
        Icon = IconSpec.Of(G.Settings),
        Title = title,
        Subtitle = note,
        PrimaryLabel = Tr("설정 열기", "Open Settings"),
        Run = () => host.OpenSettings(page),
    };

    private static string InstallTools => Tr("AI 도구 설치", "Install AI Tools");

    /// AI 사용량 with no AI on this PC, for somebody who has the AI chat on the home: what would fill it.
    private Section NoUsage() => new(Home.Name("usage"))
    {
        Items = { HomeSetting("usage", "accounts", InstallTools, Tr("설치하고 로그인하면 사용량이 표시됩니다", "Install one and sign in to see your usage")) },
    };

    private Section WorkBlock()
    {
        var block = new Section(Home.Name("aiwork"));
        if (!Settings.Current.Notices)
        {
            block.Items.Add(HomeSetting("aiwork", "notices", Tr("작업 알림", "Task Notifications"),
                Tr("작업 알림을 켜면 진행 중인 작업이 표시됩니다", "Turn on Task Notifications to see active tasks")));
            return block;
        }
        ListWork(block, Notices.HomeTurns, NoticeLog.Waiting, OpenWork, OpenWaiting);
        if (block.Items.Count == 0 && !AiUsage.Available && !T3Agent.Present)
            block.Items.Add(HomeSetting("aiwork", "accounts", InstallTools, Tr("AI 도구를 설치하면 진행 중인 작업이 표시됩니다", "Install an AI tool to see active tasks")));
        else if (block.Items.Count == 0)
            block.Items.Add(new ResultItem
            {
                Id = "aiwork:inbox",
                Kind = ItemKind.Command,
                Icon = IconSpec.Of(G.Bell),
                Title = Tr("진행 중인 작업이 없습니다", "No active tasks"),
                PrimaryLabel = Tr("알림 센터", "Notification Center"),
                StayOpen = true,
                Run = () => host.Window.Go(Mode.Inbox),
                Data = (Func<ResultItem, Row>)(i => Row.Lined(i, 0, mark: false, Theme.P.TextFaint)),
            });
        return block;
    }

    /// The jobs of `active` and the requests that wait, `asks`: one that waits appears once and before the others, with what
    /// it does but neither the tool's arguments nor the answers it offers.
    internal static void ListWork(Section block, IEnumerable<AgentTask> active, IReadOnlyList<NoticeEntry> asks, Action<AgentTask> open, Action<NoticeEntry> answer)
    {
        var jobs = asks.Select(ask => Job(FromWaiting(ask, answer), ask.Tool, true, DateTimeOffset.FromUnixTimeMilliseconds(ask.At).LocalDateTime, ask.Question)).ToList();
        foreach (var t in active.Where(t => !asks.Any(a => a.Key == t.Key)).OrderByDescending(t => t.Waiting).ThenByDescending(t => t.Since))
        {
            var item = new ResultItem
            {
                Id = "aiwork:" + t.Key,
                Kind = ItemKind.Command,
                Title = t.Title,
                PrimaryLabel = Tr("세션으로 이동", "Go to session"),
                StayOpen = true,
                Run = () => open(t),
            };
            jobs.Add(Job(item, t.Tool, t.Waiting, t.Since.ToLocalTime()));
        }
        int waiting = jobs.Count(j => j.Waits);
        if (waiting > 0) block.Note = Tr($"대기 {waiting}건", $"{waiting} waiting");
        jobs = [.. jobs.Take(HomeBlockView.ListMost)];
        block.Items.AddRange(jobs.Select(j => j.Item));
        if (jobs.Count == 0) return;
        block.Size = words => JobRows.SpecOf(jobs, words);
        block.Lay = at => JobRows.Lay(jobs, at);
    }

    /// `item` as a job of the home, `tool` at work on it since `since`.
    private static JobItem Job(ResultItem item, string? tool, bool waits, DateTime since, bool question = false)
    {
        var job = new JobItem(item, tool ?? "", waits);
        item.Subtitle = waits ? (question ? TaskTone.Reply : TaskTone.Approval) : tool;
        item.Accessory = Ago(since);
        item.Icon = IconSpec.AiOf(AiMark.KindOfTool(tool));
        if (waits) item.PrimaryLabel = JobLead.AnswerWords;
        item.Data = (Func<ResultItem, Row>)(_ => JobRows.RowOf(job));
        return job;
    }

    private void OpenWork(AgentTask turn) => OpenSession(Notices.CurrentWindow(turn));

    /// The session of an approval that still waits.
    private void OpenWaiting(NoticeEntry ask) => OpenSession(NoticeLog.Waiting.Find(x => x.Key == ask.Key)?.Open);

    /// `window`: what brings the session's window up, looked up as the line is pressed, since the work may have finished
    /// after it was drawn. Never jump to a recycled process.
    private void OpenSession(Action? window)
    {
        if (window is not { } open)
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
            block.Items.Add(HomeSetting(w.Key, "ai", Tr("T3 Code 연결", "T3 Code Connection"), T3Session.UnreachedNote));
            return block;
        }
        if (!demo)
        {
            block.Reload = () => _ = t3.LoadHome(refresh: true);
            if (!glancing) _ = t3.LoadHome();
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
                    Tr("T3에 연결하지 못했습니다. T3 Code가 켜져 있는지 확인하세요.", "Could not connect to T3. Make sure T3 Code is running."),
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

        void Start(string? project)
        {
            if (t3.HomeDraft(project) is { } chat) host.OpenChatWindow(chat);
            else Review();
        }

        var usual = new ActionItem { Title = NewThreadWords, Glyph = G.Add, StayOpen = true, Run = StartThread };

        foreach (var project in t3.ProjectOrder().ThenByDescending(p => t3.LastIn(p.Id)?.Updated).Take(DayList.Limit))
        {
            var here = new ActionItem
            {
                Title = Tr("이 프로젝트에 새 스레드", "New thread in this project"),
                SideLabel = Tr("새 대화", "New chat"),
                Keys = "Ctrl+Enter",
                Glyph = G.Add,
                StayOpen = true,
                Run = () => Start(project.Id),
            };
            if (t3.LastIn(project.Id) is not { } row)
            {
                var empty = ProjectRow("t3project:" + project.Id, project.Title, null, null);
                (empty.Tip, empty.PrimaryLabel, empty.Run, empty.MoreActions) = (project.Root, here.Title, here.Run, () => [here, usual]);
                block.Items.Add(empty);
                continue;
            }
            var item = ProjectRow("t3project:" + project.Id, project.Title, row.Title, row.Updated.ToLocalTime());
            item.Tip = string.Join("\n", new[] { row.Title, project.Root }.Where(line => line is { Length: > 0 }));
            item.PrimaryLabel = Tr("최근 대화 이어가기", "Continue recent chat");
            item.Run = () =>
            {
                if (t3.Resume(row, host.Chats.Threads) is { } chat) host.OpenChatWindow(chat);
                else Review();
            };
            item.Side = here;
            item.MoreActions = () => [here, new ActionItem
            {
                Title = Tr("최근 대화를 T3에서 열기", "Open recent chat in T3"),
                Glyph = G.NewWindow,
                StayOpen = true,
                Run = () =>
                {
                    if (t3.ResumeRow(row) is null) Review();
                    else if (!T3Threads.OpenThread(row.Id)) host.Window.ShowToast(Tr("T3를 열지 못했습니다", "Could not open T3"));
                },
            }, usual];
            block.Items.Add(item);
        }
        if (block.Items.Count > 0) ProjectsOnHome(block);
        else
            block.Items.Add(new ResultItem
            {
                Id = "t3project:" + T3Chats.ScratchKey,
                Kind = ItemKind.Ai,
                Title = Tr("폴더 없이", "No folder"),
                Accessory = Tr("새 대화", "New chat"),
                Icon = IconSpec.Of(G.Add),
                PrimaryLabel = usual.Title,
                StayOpen = true,
                Run = () => Start(null),
            });
        return block;
    }

    private static string NewThreadWords => Tr("새 T3 스레드", "New T3 Thread");

    /// A chat in the project last used, as the AI chat window starts one: another can be picked there.
    private void StartThread() => host.OpenChatWindow(host.Chats.T3.Draft());

    /// The head and the places of a block of projects.
    private void ProjectsOnHome(Section block)
    {
        block.Choice = () => Section2.Adder(Tr("새 대화", "New chat"), NewThreadWords, StartThread);
        DayList.Bind(block, notes: true);
    }

    /// A project's row: its name, the title of its last chat after it and when that was at the end. Without a chat, the
    /// name alone.
    private static ResultItem ProjectRow(string id, string title, string? chat, DateTime? at) => new()
    {
        Id = id,
        Kind = ItemKind.Ai,
        Title = title,
        Subtitle = chat is { Length: > 0 } ? chat : null,
        Accessory = at is { } t ? WhenShort(t) : null,
        Icon = IconSpec.Of(G.Folder),
        StayOpen = true,
    };
}
