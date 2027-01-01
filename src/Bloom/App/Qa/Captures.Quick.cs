using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set quick`: the launcher's quick AI with made-up conversations (never sent), in each 스타일 and theme: an
/// answer with a table, bars and code, the earlier conversations' panel over it, the chat's actions, more conversations
/// than the panel holds, a new conversation, the same conversation in the AI chat window, and the smallest launcher in
/// each 스타일.
internal static partial class Captures
{
    private static async Task QuickScreens(Host host, Launcher w, string dir)
    {
        var s = Settings.Current;
        string was = s.UiStyle, l = Lang.Code;
        var talk = QuickTalk();
        var kept = host.Chats.Threads.ToList(); // the demo's own, away for the pictures
        host.Chats.Threads.Clear();
        host.Chats.Threads.AddRange(QuickPast());
        try
        {
            foreach (string style in DrawnStyles)
            {
                s.UiStyle = style;
                UiStyle.RaiseChanged();
                foreach (string theme in new[] { "dark", "light" })
                {
                    Theme.Apply(theme);
                    string p = $"{l}-{style}-{theme}";
                    w.ShowChat(talk);
                    await Snap(w, dir, $"{p}-1-chat");
                    w.PastForQa(true, 1);
                    await Task.Delay(500); // grown
                    await Snap(w, dir, $"{p}-2-past");
                    w.PastForQa(false);
                    w.OpenActions();
                    await Snap(w, dir, $"{p}-3-more");
                    w.CloseActionsForQa();
                }
            }
            s.UiStyle = UiStyle.DefaultKey;
            UiStyle.RaiseChanged();
            Theme.Apply("dark");
            host.Chats.Threads.AddRange(QuickPast().Select((t, i) => new ChatThread { Id = "qa-more-" + i, Title = t.Title, Model = t.Model, Updated = t.Updated }));
            var (width, height) = (w.Width, w.Height);
            await Task.Delay(300); // drawn in this style first: the body's new size closes the panel
            w.PastForQa(true);
            await Task.Delay(500);
            await Snap(w, dir, $"{l}-default-dark-4-past-many");
            w.PastForQa(false);
            (w.Width, w.Height) = (LauncherSize.MinWidth, LauncherSize.MinHeight);
            await Snap(w, dir, $"{l}-default-dark-5-small");
            w.PastForQa(true);
            await Task.Delay(500);
            await Snap(w, dir, $"{l}-default-dark-6-small-past");
            w.PastForQa(false);
            (w.Width, w.Height) = (width, height);
            w.ShowChat(host.Chats.New());
            await Snap(w, dir, $"{l}-default-dark-7-new");
            Theme.Apply("light");
            await Snap(w, dir, $"{l}-default-light-7-new");
            Theme.Apply("dark");
            await SmallNew(host, w, dir, $"{l}-default-dark-9-small-new");
            var cw = new ChatWindow(host, talk) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
            cw.Show();
            await Task.Delay(400);
            await cw.Dispatcher.InvokeAsync(() => cw.Capture(Path.Combine(dir, $"{l}-default-dark-8-window.png")), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            cw.Close();
            s.UiStyle = UiStyle.GlassKey;
            UiStyle.RaiseChanged();
            Theme.Apply("dark");
            w.ShowChat(talk);
            (w.Width, w.Height) = (LauncherSize.MinWidth, LauncherSize.MinHeight);
            await Snap(w, dir, $"{l}-glass-dark-5-small");
            w.PastForQa(true);
            await Task.Delay(500);
            await Snap(w, dir, $"{l}-glass-dark-6-small-past");
            w.PastForQa(false);
            (w.Width, w.Height) = (width, height);
            await SmallNew(host, w, dir, $"{l}-glass-dark-9-small-new");
            w.ShowChat(host.Chats.New());
            await Snap(w, dir, $"{l}-glass-dark-7-new");
            Theme.Apply("light");
            await Snap(w, dir, $"{l}-glass-light-7-new");
        }
        finally
        {
            w.PastForQa(false);
            s.UiStyle = was;
            host.Chats.Threads.Clear();
            host.Chats.Threads.AddRange(kept);
            Theme.Apply(s.Theme);
            UiStyle.RaiseChanged();
        }
    }

    /// A new conversation in the smallest launcher with as many accounts as it says, the last one nearly used up.
    private static async Task SmallNew(Host host, Launcher w, string dir, string name)
    {
        var (width, height) = (w.Width, w.Height);
        var known = AiUsage.Accounts.ToArray();
        var work = new AiAccount { Id = "qa-work", Kind = "claude", Alias = Tr("회사", "Work") };
        AiAccounts.All.Add(work);
        try
        {
            AiUsage.SetForQa([.. known, new("Claude", "Max", [new(Tr("주간", "Weekly"), 94, DateTime.Now.AddDays(2), UsageLimit.WeekMins)], DateTime.Now) { Id = work.Id }]);
            (w.Width, w.Height) = (LauncherSize.MinWidth, LauncherSize.MinHeight);
            w.ShowChat(host.Chats.New());
            await Snap(w, dir, name);
        }
        finally
        {
            AiAccounts.All.Remove(work);
            AiUsage.SetForQa(known);
            (w.Width, w.Height) = (width, height);
        }
    }

    /// Two questions about a server log, answered with a table of shares and a line of code.
    private static ChatThread QuickTalk()
    {
        var t = new ChatThread { Id = "qa-quick", Title = Tr("로그 분석", "Log analysis"), Model = "sonnet", Updated = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() };
        void Said(string role, string text) => t.Messages.Add(new ChatMessage { Role = role, Text = text });
        Said("user", Tr("어제 서버 로그에서 에러가 몰린 시간대 찾아줘", "Find when the errors piled up in yesterday's server log"));
        Said("assistant", Tr("오전 3시에서 4시 사이에 에러의 **62%**가 몰려 있습니다. 정기 백업이 도는 시간과 겹칩니다.\n\n| 시간 | 에러 | 비율 |\n| --- | --- | --- |\n| 02시 | 41 | 9% |\n| 03시 | 287 | 62% |\n| 04시 | 58 | 13% |\n| 05시 | 22 | 5% |\n\n백업을 5시로 옮긴 뒤 하루만 다시 보면 원인인지 확인할 수 있습니다.",
            "**62%** of the errors fall between 3 and 4 am, when the regular backup runs.\n\n| Hour | Errors | Share |\n| --- | --- | --- |\n| 2 am | 41 | 9% |\n| 3 am | 287 | 62% |\n| 4 am | 58 | 13% |\n| 5 am | 22 | 5% |\n\nMove the backup to 5 and look again after a day to see whether it is the cause."));
        Said("user", Tr("백업을 5시로 옮기는 명령도 알려 주세요", "Show me how to move the backup to 5"));
        Said("assistant", Tr("예약 작업에서 백업 줄의 시각만 바꾸면 됩니다. 앞의 0 3을 0 5로 고치세요.\n\n```\n0 5 * * * /usr/local/bin/backup.sh\n```\n\n저장하면 내일부터 새벽 5시에 실행됩니다. 바뀌었는지는 crontab -l로 확인할 수 있습니다.",
            "Change only the hour on the backup's line of the scheduled jobs. Turn the 0 3 at its start into 0 5.\n\n```\n0 5 * * * /usr/local/bin/backup.sh\n```\n\nOnce saved it runs at 5 am from tomorrow. crontab -l shows whether it changed."));
        return t;
    }

    /// Earlier conversations with each AI, the first one waiting for a yes.
    private static List<ChatThread> QuickPast()
    {
        const long minute = 60_000, day = 24 * 60 * minute;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        ChatThread Past(string id, string title, string model, long ago)
        {
            var t = new ChatThread { Id = "qa-past-" + id, Title = title, Model = model, Created = now - ago, Updated = now - ago };
            t.Messages.Add(new ChatMessage { Role = "user", Text = title });
            t.Messages.Add(new ChatMessage { Role = "assistant", Text = Tr("정리했습니다.", "Here it is.") });
            return t;
        }
        var waits = Past("login", Tr("로그인 범위 정하기", "Setting the sign-in scope"), "sonnet", 2 * minute);
        waits.Messages[^1].ApprovalWait = true;
        return
        [
            waits,
            Past("sales", Tr("3분기 매출 정리", "Q3 sales summary"), "chatgpt", 4 * minute),
            Past("keys", Tr("런처 단축키 정리", "Launcher shortcuts"), "sonnet", 63 * minute),
            Past("mail", Tr("영어 메일 다듬기", "Polishing an email"), "sonnet", day),
            Past("trip", Tr("제주 3박 일정", "Three nights in Lisbon"), "omp:gemini-3-pro", 4 * day),
        ];
    }
}
