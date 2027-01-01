using System;
using System.Threading.Tasks;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Addons;

/// 설정 > 작업 알림 > 카드를 누르면 > 작업표시줄 AI 패널: a Claude Code or Codex turn's card opens the session's chat in the
/// taskbar add-on's usage details (protocol §5, cmd "chat"); while the add-on can't show it, the card goes to the app.
internal static class TaskbarChat
{
    internal enum Need
    {
        None,
        Addon, // not installed, off, or not running
        Compatibility, // the selected route and the running host do not agree
        Meter, // the taskbar has no usage bar to open the panel from
        Chat, // the session list or chat panel is off
        Export, // without the exported account the add-on may accept a command but display no panel
    }

    /// What the add-on still needs before it can show a chat.
    public static Need Missing()
    {
        var a = AddonHub.Taskbar;
        if (!a.On || a.Status() is not { State: AddonState.Running, Note: not RunningNote.Native } status) return Need.Addon;
        if (!TaskbarChatSetup.Possible(a) || a.Values!.TaskbarRoute == TaskbarMode.Route.Native) return Need.Addon;
        if (!TaskbarMode.WindowsHost(a.Values!.TaskbarRoute, status) && !TaskbarMode.OwnHost(a.Values.TaskbarRoute, status)) return Need.Compatibility;
        return Missing(a.Values!.Bool("usage.enabled"), TaskbarChatSetup.PanelOn(a), UsageExport.On);
    }

    internal static Need Missing(bool meter, bool panel, bool export) =>
        !meter ? Need.Meter : !panel ? Need.Chat : !export ? Need.Export : Need.None;

    /// A turn's key ("claude:<id>", "codex:<id>", as ClaudeWatch and CodexWatch make them) as the command's source and
    /// session; null for any other.
    internal static (string source, string session)? Session(string key)
    {
        int colon = key.IndexOf(':', StringComparison.Ordinal);
        if (colon <= 0 || colon == key.Length - 1) return null;
        string source = key[..colon];
        return source is "claude" or "codex" ? (source, key[(colon + 1)..]) : null;
    }

    /// The click of a turn's card: its chat in the taskbar under that setting, else `app` (the session's window).
    public static Action? Click(string key, Action? app) =>
        Session(key) is { } s ? OnClick(app, () => _ = Open(s.source, s.session, app)) : app;

    // A waiting card or a history entry can outlive a change to the click destination.
    internal static Action? OnClick(Action? app, Action panel)
    {
        if (app is null && Settings.Current.NoticeClick != "taskbar") return null;
        return () =>
        {
            if (Settings.Current.NoticeClick == "taskbar") panel();
            else app?.Invoke();
        };
    }

    private static async Task Open(string source, string session, Action? app)
    {
        bool ok = false;
        try
        {
            if (Missing() == Need.None && AddonHub.Taskbar.Values is { } values)
            {
                if (values.TaskbarRoute == TaskbarMode.Route.Own)
                    ok = await OwnTaskbarChat.Show(values, source, session).ConfigureAwait(true);
                else if (TaskbarMode.CanUseWindowsHost(values))
                {
                    Win32.AllowSetForegroundWindow(-1); // Explorer brings its popup forward
                    ok = (await AddonHub.Taskbar.Commands.Send(TaskbarCommands.Chat(source, session)).ConfigureAwait(true)).Ok;
                }
            }
        }
        catch (Exception e)
        {
            Log.Error("taskbar chat", e);
        }
        if (!ok) app?.Invoke();
    }
}
