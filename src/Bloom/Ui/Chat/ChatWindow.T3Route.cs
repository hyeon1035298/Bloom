using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The same destination in the caption of both a Bloom chat run by T3 and a thread opened from T3.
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
        string key = (host.Chats.GroupOf(t)?.Name ?? "") + "\n" + NameOf(t);
        return AiModels.IsT3(t.Model) ? key + "\n" + t.SessionId + "\n" + T3ProjectName(t) + "\n" + T3Chats.IsDraft(t) : key;
    }

    private string T3ProjectName(ChatThread t) => T3.ProjectKey(t) switch
    {
        T3Chats.ScratchKey => Tr("폴더 없이", "No folder"),
        null => "",
        var key => T3.Projects.FirstOrDefault(p => p.Id == key)?.Title ?? Tr("다른 폴더", "Other Folders"),
    };

    private SmoothBorder OpenT3Button(string id) => GhostButton(G.NewWindow, Tr("T3에서 열기", "Open in T3"), () =>
    {
        if (!T3Threads.OpenThread(id)) ShowToast(Tr("T3를 열지 못했어요", "Could not open T3"));
    });

    private SmoothBorder T3Badge(ChatThread t)
    {
        bool? online = T3Online;
        bool choose = T3Chats.IsDraft(t);
        string name = T3ProjectName(t);
        string state = online switch
        {
            true => Tr("T3 연결됨", "Connected to T3"),
            false => Tr("T3 연결 끊김", "Disconnected from T3"),
            null => Tr("T3 연결 확인 중", "Checking the T3 connection"),
        };
        string tip = state + (name.Length > 0 ? "\n" + name : "");
        if (choose) tip += "\n" + Tr("T3 프로젝트 선택", "Choose a T3 project");
        var line = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
        var dot = new Ellipse
        {
            Width = 6,
            Height = 6,
            Margin = new Thickness(0, 1, 6, 0),
            Fill = online switch { true => Theme.P.Ok, false => Theme.P.Warn, null => Theme.P.TextFaint },
        };
        line.Children.Add(dot);
        line.Children.Add(Theme.T("T3", 11, Theme.P.Text, Theme.Semi, false));
        if (choose)
        {
            var arrow = Theme.Glyph(G.Down, 9, Theme.P.TextDim);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            arrow.Margin = new Thickness(7, 1, 0, 0);
            DockPanel.SetDock(arrow, Dock.Right);
            line.Children.Add(arrow);
        }
        if (name.Length > 0)
        {
            var slash = Theme.T("/", 11, Theme.P.TextFaint, Theme.Regular, false);
            slash.Margin = new Thickness(6, 0, 6, 0);
            line.Children.Add(slash);
            var label = Theme.T(name, 11, Theme.P.TextDim, Theme.Medium);
            label.MaxWidth = 136;
            label.TextTrimming = TextTrimming.CharacterEllipsis;
            line.Children.Add(label);
        }
        var badge = new SmoothBorder
        {
            Background = Theme.P.Key,
            Role = () => Radii.Control(6),
            Padding = new Thickness(8, 4, 8, 4),
            VerticalAlignment = VerticalAlignment.Center,
            Child = line,
            ToolTip = tip,
            Focusable = choose,
        };
        AutomationProperties.SetName(badge, tip);
        if (choose)
        {
            void OpenProjects()
            {
                if (!ReferenceEquals(thread, t) || !T3Chats.IsDraft(t) || checkingSend) return;
                string? key = T3.ProjectKey(t);
                var items = T3.Projects.Select(p => new PickerItem(p.Title, p.Root, Checked: p.Id == key,
                    Run: () => PickFolder(t, p.Id))).ToList();
                items.Add(new PickerItem(Tr("폴더 없이", "No folder"), Checked: key == T3Chats.ScratchKey, Run: () => PickFolder(t, null)));
                picker.Open(items, badge, above: false);
            }
            badge.Cursor = Cursors.Hand;
            badge.MouseEnter += (_, _) => badge.Background = Theme.P.Hover;
            badge.MouseLeave += (_, _) => badge.Background = Theme.P.Key;
            badge.MouseLeftButtonUp += (_, e) => { e.Handled = true; OpenProjects(); };
            badge.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Space or Key.Enter or Key.Down)) return;
                e.Handled = true;
                OpenProjects();
            };
        }
        return badge;
    }

    private void PaintT3Notice()
    {
        if (!IsT3Chat || T3Online != false)
        {
            t3Notice.Visibility = Visibility.Collapsed;
            t3Notice.Content = null;
            return;
        }
        string reason = !Settings.Current.T3Link ? Tr("T3 Code 연결이 꺼져 있습니다.", "T3 Code connection is off.")
            : !T3Allowed ? Tr("‘AI 채팅에 T3 사용’이 꺼져 있습니다.", "“Use T3 Code for AI chat” is off.")
            : Tr("T3에 연결할 수 없습니다.", "Cannot connect to T3.");
        var line = new DockPanel { Margin = new Thickness(14, 9, 10, 0), Cursor = Cursors.Arrow };
        if (T3Allowed)
        {
            var retry = TextButton(G.Refresh, Tr("다시 연결", "Reconnect"), () => _ = RetryT3());
            retry.Focusable = true;
            retry.KeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Enter or Key.Space)) return;
                e.Handled = true;
                _ = RetryT3();
            };
            retry.Margin = new Thickness(10, 0, 0, 0);
            DockPanel.SetDock(retry, Dock.Right);
            line.Children.Add(retry);
        }
        var note = Theme.T(reason, 12, Theme.P.Warn, Theme.Medium, false);
        note.TextWrapping = TextWrapping.Wrap;
        note.VerticalAlignment = VerticalAlignment.Center;
        note.ToolTip = T3Allowed ? T3Session.UnreachedNote : reason;
        line.Children.Add(note);
        t3Notice.Content = line;
        t3Notice.Visibility = Visibility.Visible;
    }

    private void PaintT3SendKey()
    {
        bool enabled = !IsT3Chat || T3Stops || (!checkingSend && t3Notice.Visibility != Visibility.Visible);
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
            t3Menu?.Cancel();
            t3Switches = now;
            WatchT3();
            BuildList();
            OnT3Connection();
            if (T3.Present) _ = T3.Reconnect();
        });
    }

    private async Task RetryT3()
    {
        if (!IsT3Chat || !T3Allowed) return;
        await T3.Reconnect();
        if (!IsVisible || !IsT3Chat) return;
        if (T3Online == false && T3Allowed) ShowToast(T3Session.UnreachedNote);
        FocusComposer(); // never submit the draft on reconnect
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
