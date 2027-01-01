using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A chat T3 runs, a Bloom chat or a thread opened from T3: whether T3 can be reached, and the way of a message to it.
internal sealed partial class ChatWindow
{
    private readonly ContentControl t3Notice = new() { Visibility = Visibility.Collapsed, HorizontalContentAlignment = HorizontalAlignment.Stretch };
    private (bool Shared, bool Chat) t3Switches = (Settings.Current.T3Link, Settings.Current.AiViaT3);
    private bool checkingSend;

    private bool IsT3Chat => !labSide && (thread.T3 is not null || AiModels.IsT3(thread.Model));
    private bool T3Allowed => Settings.Current.T3Link && (thread.T3 is not null || Settings.Current.AiViaT3);
    private bool? T3Online => T3Allowed && T3.Present ? T3.Connected : false;

    private string BloomTitleKey(ChatThread t)
    {
        string key = (host.Chats.GroupOf(t)?.Name ?? "") + "\n" + NameOf(t) + "\n" + Waiting(t) + "\n" + ApprovalShows(t);
        return AiModels.IsT3(t.Model) ? key + "\n" + t.SessionId + "\n" + FolderMenu.NameOf(T3, t) + "\n" + T3Chats.IsDraft(t) : key;
    }

    private SmoothBorder OpenT3Button(string id) => HeadKey.Make(G.NewWindow, Tr("T3에서 열기", "Open in T3"), null, () =>
    {
        if (!T3Threads.OpenThread(id)) ShowToast(Tr("T3를 열지 못했습니다", "Could not open T3"));
    });

    private void PaintT3Notice()
    {
        if (!IsT3Chat || T3Online != false)
        {
            t3Notice.Visibility = Visibility.Collapsed;
            t3Notice.Content = null;
            return;
        }
        string reason = (T3Allowed ? null : T3Session.OffReason) ?? Tr("T3에 연결하지 못했습니다. T3 Code가 켜져 있는지 확인하세요.", "Could not connect to T3. Make sure T3 Code is running.");
        var line = new DockPanel { Margin = new Thickness(14, 9, 10, 0), Cursor = Cursors.Arrow };
        if (T3Allowed)
        {
            var retry = TextButton(G.Refresh, Tr("다시 연결", "Reconnect"), () => _ = RetryT3());
            retry.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(retry, Dock.Right);
            line.Children.Add(retry);
        }
        var note = Theme.T(reason, TextSize.Aside, Theme.P.Warn, Theme.Regular, false);
        note.TextWrapping = TextWrapping.Wrap;
        note.VerticalAlignment = VerticalAlignment.Center;
        note.ToolTip = T3Allowed ? T3Session.UnreachedNote : reason;
        line.Children.Add(note);
        t3Notice.Content = line;
        t3Notice.Visibility = Visibility.Visible;
    }

    private void PaintT3SendKey()
    {
        bool enabled = !IsT3Chat || Stops || (!checkingSend && t3Notice.Visibility != Visibility.Visible);
        sendKey.IsEnabled = enabled;
        sendKey.Opacity = enabled ? 1 : 0.4;
    }

    private void OnT3Connection()
    {
        if (IsT3Chat && !Dispatcher.HasShutdownStarted) Header();
    }

    private void OnT3Settings()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            var now = (Settings.Current.T3Link, Settings.Current.AiViaT3);
            if (!IsLoaded || now == t3Switches) return;
            ClosePickers();
            t3Switches = now;
            WatchT3();
            BuildList();
            OnT3Connection();
            if (T3.Present) _ = T3.Reconnect();
        });
    }

    private async Task RetryT3(bool fromSide = false)
    {
        // The side also lists T3 while the open chat runs locally. Reconnect without touching that chat or its draft.
        if (!fromSide && (!IsT3Chat || !T3Allowed)) return;
        var before = thread;
        await T3.Reconnect();
        if (!IsVisible || !Settings.Current.T3Link) return;
        if (T3.Connected == false) ShowToast(T3Session.UnreachedNote);
        if (!fromSide && ReferenceEquals(before, thread) && IsT3Chat) FocusComposer();
    }

    private async Task ConfirmT3Send(ChatThread target, string text)
    {
        if (t3Menu?.Applying == true || t3Menu?.IsOpen == true) return;
        checkingSend = true;
        PaintT3SendKey();
        var typed = input.Text;
        var attached = files.ToArray();
        string? question = T3Chats.QuestionId(target);
        int version = composerVersion;
        try
        {
            if (T3Chats.IsDraft(target) && target.T3ProjectKey is null && (T3.ProjectKey(target) is null || T3.ListState == "loading"))
            {
                if (!await T3.EnsureProjects())
                {
                    if (IsVisible && ReferenceEquals(thread, target)) ShowToast(T3Session.UnreachedNote);
                    return;
                }
                if (!ReferenceEquals(thread, target) || !IsVisible || !T3Allowed || input.Text != typed || !files.SequenceEqual(attached)) return;
                T3.SyncDraft(target);
            }
            var before = (typed, target.Model, target.SessionId, target.T3?.ThreadId, Project: T3.ProjectKey(target), Options: target.T3?.Options ?? target.T3Options);
            if (!await T3.CheckConnection() || !IsVisible || !ReferenceEquals(thread, target) || !IsT3Chat ||
                !T3Allowed || target.T3 is { ViewOnly: true } || target.Busy && target.T3 is not { ThreadId: not null }) return;
            // A check can finish after the user changed conversations, project, text or files.
            if (before != (input.Text, target.Model, target.SessionId, target.T3?.ThreadId, T3.ProjectKey(target), target.T3?.Options ?? target.T3Options) ||
                version != composerVersion || question != T3Chats.QuestionId(target) || !files.SequenceEqual(attached)) return;
            if (target.T3 is null && T3Chats.IsDraft(target)) target.T3ProjectKey = before.Project;
            SubmitChat(text);
        }
        catch (OperationCanceledException) when (!IsVisible || Dispatcher.HasShutdownStarted) { }
        finally
        {
            checkingSend = false;
            PaintT3SendKey();
        }
    }
}
