using System;
using System.Linq;
using System.Windows.Threading;
using Bloom.Addons;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// Settings that depend on another page link to the original controls. No second switches or automatic opt-ins.
internal sealed partial class SettingsView
{
    // Keep the order stable while editing. The next visit starts with the route the user actually chose.
    private readonly bool t3First = Settings.Current.AiViaT3 || Settings.Current.UsageFromT3;

    private void GoGroup(string page, string group, string? setting = null)
    {
        Go(page);
        // Clearing the search field queues a Background rebuild. Select on that page, not the old results.
        Dispatcher.BeginInvoke(() =>
        {
            if (current == PageOf(page) && lastFilter.Length == 0) ScrollGroup(group, setting);
        }, DispatcherPriority.ContextIdle);
    }

    private void T3Group(Settings s, string filter)
    {
        string state = !s.T3Link
            ? Tr("연결이 꺼져 있어 Bloom을 사용합니다. 아래 선택은 다시 연결하면 적용됩니다", "Bloom is in use while the connection is off. The choices below take effect when you reconnect")
            : s.AiViaT3
                ? Tr("새 대화와 빠른 AI는 T3 Code로 보냅니다. 연결이 끊겨도 다른 AI로 보내지 않습니다", "New chats and Quick AI go to T3 Code. If disconnected, nothing is sent to another AI")
                : Tr("새 대화와 빠른 AI는 Bloom을 사용합니다", "New chats and Quick AI use Bloom");
        Header("T3 Code", state, (Tr("작업 알림", "Task Notifications"), () => Go("notices")));
        SwitchRow(Tr("T3 Code 연결", "T3 Code Connection"), Hover(Tr("작업 카드와 작업표시줄 애드온에서 T3 Code 스레드에 보내고, 질문에 답하고, 정지합니다", "Send to T3 Code threads, answer questions, and stop runs from work cards and the taskbar add-on")), s.T3Link, v =>
        {
            s.T3Link = v;
            T3Lines.Changed();
            if (s.UsageFromT3) AiUsage.SourceChanged();
            RebuildSoon();
        }, filter);
        // both need the connection above: with it off, Bloom asks T3 nothing and these wait
        indenting = true;
        dimming = !Features.On("chat");
        SwitchRow(Tr("AI 채팅에 T3 사용", "Use T3 Code for AI chat"), Hover(Tr("새 대화와 빠른 AI는 T3 Code 스레드로 실행됩니다. T3 Code에서처럼 묻지 않고 파일을 고치거나 명령을 실행할 수 있습니다", "New chats and Quick AI run as T3 Code threads. As in T3 Code, they can edit files and run commands without asking"), Tr("묻지 않고 파일을 고치거나 명령을 실행할 수 있습니다", "Can edit files and run commands without asking")), s.AiViaT3, v =>
        {
            s.AiViaT3 = v;
            RebuildSoon();
        }, filter);
        EndGate();
        SwitchRow(Tr("T3에서 사용량 받기", "Usage from T3 Code"), Hover(Tr("T3 Code에서 쓰는 계정은 T3가 알려 준 한도를 보여 주고, Bloom은 따로 확인하지 않습니다", "Shows the limits T3 Code reports for the accounts it uses, and Bloom does not check them itself")), s.UsageFromT3, v =>
        {
            s.UsageFromT3 = v;
            if (s.T3Link) AiUsage.SourceChanged();
        }, filter);
        indenting = false;
    }

    private void CardRoute(Settings s, string filter)
    {
        if (collected is not null || !s.AddonsOn.Contains(RunCardProtocol.PipeKind)) return;
        var addon = (listedAddons ?? AddonHub.Listed.ToList()).FirstOrDefault(a => a.Id == RunCardProtocol.PipeKind);
        if (addon is null) return;
        string name = AddonCatalog.Find(addon.Id)?.Title(Lang.Code) ?? addon.Manifest?.Title(Lang.Code) ?? addon.Id;
        var note = s.Notices
            ? Tr("작업 카드에 보이는 작업은 중복 알림을 띄우지 않습니다. 카드에 없으면 Bloom이 알립니다", "Bloom skips duplicate notices for tasks shown on a work card. If the card does not show the task, Bloom notifies you")
            : Tr("Bloom 알림은 꺼져 있어도 작업 카드는 표시됩니다", "Work cards can still appear when Bloom notifications are off");
        Add(name, Hover(note), null, () => Go(AddonPageKey(addon.Id)), null, filter);
    }

    private void ApprovalRoute(bool card, string filter)
    {
        var s = Settings.Current;
        LineWords note = !s.Notices || !s.NoticeApprove
            ? Tr("Claude Code 승인을 받으려면 ‘작업 알림’과 ‘알림 카드에서 승인’을 모두 켜세요", "To receive Claude Code approvals, turn on both Task Notifications and Approve from notification card")
            : Hover(card
                ? Tr("작업 카드에 승인 요청이 표시되지 않으면 Bloom 알림에서 답할 수 있습니다", "If a work card cannot show an approval request, you can respond in a Bloom notification")
                : Tr("Claude Code 승인 요청은 Bloom 알림에서 받습니다", "Claude Code approval requests appear in Bloom notifications"));
        Header(Tr("작업 알림", "Task Notifications"));
        Add(Tr("알림 카드에서 승인", "Approve from notification card"), note, null, () =>
        {
            if (s.Notices) GoGroup("notices", Tr("알릴 일", "Events to Notify"), Tr("알림 카드에서 승인", "Approve from notification card"));
            else Go("notices");
        }, null, filter);
    }

    private void PanelRoute(TaskbarChat.Need need, string filter)
    {
        Add(Tr("작업표시줄 AI 패널 설정", "Taskbar AI panel settings"), null, null, () =>
        {
            if (need is TaskbarChat.Need.Addon or TaskbarChat.Need.Compatibility) Go("taskbar");
            else if (need is TaskbarChat.Need.Meter or TaskbarChat.Need.Export)
                GoGroup("taskbar", Tr("작업표시줄 트레이", "Taskbar Tray"),
                    need == TaskbarChat.Need.Meter ? Tr("AI 사용량", "AI Usage") : Tr("사용량 파일 내보내기 꺼짐", "Usage file export is off"));
            else GoGroup("taskbar", Tr("작업표시줄 AI 패널", "Taskbar AI panel"));
        }, null, filter);
    }

    private void TaskbarSessions(AddonSchema schema, AddonValues values, string filter)
    {
        if (schema["usage.sessions"] is null) return;
        bool meter = values.Bool("usage.enabled");
        string? note = !meter ? Tr("작업표시줄 트레이에서 AI 사용량을 켜야 합니다", "Turn on AI Usage in Taskbar Tray first")
            : !UsageExport.On ? Tr("사용량 파일 내보내기 꺼짐", "Usage file export is off")
            : schema["usage.chat"] is not null && !values.Bool("usage.sessions") && values.Bool("usage.chat") ? Tr("세션 보기가 꺼져 있어 채팅 패널이 열리지 않습니다", "The chat panel cannot open while the session list is off")
            : null;
        string tray = Tr("작업표시줄 트레이", "Taskbar Tray");
        Header(Tr("작업표시줄 AI 패널", "Taskbar AI panel"), note, !meter || !UsageExport.On
            ? (tray, () => GoGroup("taskbar", tray, !meter ? Tr("AI 사용량", "AI Usage") : Tr("사용량 파일 내보내기 꺼짐", "Usage file export is off")))
            : (Tr("작업 알림", "Task Notifications"), () => Go("notices")));
        SchemaRow(schema, values, "usage.sessions", filter, rebuild: true);
        if (schema["usage.chat"] is not { } chat) return;
        indenting = true;
        if (chat.About?.Shown is { Length: > 0 } about) Tip(about);
        SchemaRow(schema, values, "usage.chat", filter,
            sub: Hover(Tr("세션을 누르면 최근 대화와 입력창이 열립니다. T3 대화에 보내려면 T3 Code 연결을 켜세요", "Select a session to see recent messages and the input box. Turn on T3 Code Connection to send to T3 chats")), rebuild: true);
        indenting = false;
    }
}
