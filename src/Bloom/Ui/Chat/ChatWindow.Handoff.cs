using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// T3에서 이어 하기: a Bloom conversation carried into a new T3 thread. A card over the window asks where (a T3 project
/// or 폴더 없이), on which model (by default the closest to the chat's own, T3Chats.HandoffModel) and what to add; the
/// thread starts with the whole conversation (T3Chats.Handoff) and opens at once. The conversation stays, with a line
/// that leads to the thread.
internal sealed partial class ChatWindow
{
    private Grid? handoff;

    private async void StartHandoff()
    {
        if (handoff is not null || !T3.Present || thread.T3 is not null || thread.Messages.Count == 0) return;
        var from = thread;
        picker.Close();
        menu.Close();
        t3Menu?.Cancel();
        var catalog = await T3.Capabilities(fresh: true);
        if (!ReferenceEquals(from, thread) || handoff is not null) return;
        if (catalog is null) { ShowToast(T3Session.UnreachedNote); return; }

        string? project = Settings.Current.T3Project is { } last && last != T3Chats.ScratchKey && T3.Projects.Any(p => p.Id == last) ? last : T3.Projects.FirstOrDefault()?.Id;
        var destination = new T3Ref();
        var choice = new ChatThread { T3 = destination };
        bool going = false;
        var sheet = new Grid();
        string? ProjectModel() => T3.Projects.FirstOrDefault(p => p.Id == project) is { Instance: { Length: > 0 } i, Model: { Length: > 0 } m } ? AiModels.T3(i, m) : null;

        var card = new StackPanel();
        var head = Theme.T(Tr("T3에서 이어 하기", "Continue in T3"), 15, Theme.P.Text, Theme.Semi, false);
        card.Children.Add(head);
        var sub = Theme.T(Hangul.KeepAll(Tr("이 대화를 모두 담아 T3에 새 스레드를 만듭니다. 전체 접근으로 시작합니다.", "Starts a new T3 thread with this whole chat, in full access.")), 12, Theme.P.TextFaint, Theme.Regular, false);
        sub.TextWrapping = TextWrapping.Wrap;
        sub.Margin = new Thickness(0, 4, 0, 16);
        card.Children.Add(sub);

        var projectHost = new ContentControl();
        var modelHost = new ContentControl();
        var extra = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 13,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 60,
            MaxHeight = 140,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Padding = new Thickness(0),
            Template = Launcher.BareTextBox(),
        };
        void OpenModelPicker(Dropdown anchor)
        {
            if (going || t3Menu is { Applying: true } or { IsOpen: true }) return;
            t3Menu = new T3ModelMenu(T3, choice, quick: false,
                () => IsVisible && ReferenceEquals(handoff, sheet) && ReferenceEquals(thread, from) && !going,
                ShowToast, PaintModels, () => extra.Focus(), handoff: true);
            t3Menu.Ended += menu => { if (ReferenceEquals(t3Menu, menu)) t3Menu = null; };
            _ = t3Menu.Open(anchor);
        }
        void PaintModels()
        {
            destination.ProjectId = project;
            destination.Scratch = project is null;
            choice.T3ProjectKey = project ?? T3Chats.ScratchKey;
            if (!choice.T3ModelPicked) choice.Model = T3Chats.HandoffModel(from.Model, T3.Models(), ProjectModel()) ?? AiModels.T3Unset;
            if (AiModels.T3Parts(choice.Model) is not { } p)
            {
                modelHost.Content = Theme.T(Tr("T3에 고를 수 있는 모델이 없습니다", "No models available in T3"), 12, Theme.P.Warn, Theme.Regular, false);
                return;
            }
            string account = T3.Catalog?.Instance(p.Instance)?.Name ?? p.Instance;
            string label = T3.ModelLabel(choice.Model);
            modelHost.Content = new Dropdown(new[] { (choice.Model, label, (string?)account) }, choice.Model)
            {
                ToolTip = account + " · " + label,
                OpenPicker = OpenModelPicker,
            };
        }
        var places = T3.Projects.Select(p => (p.Id, p.Title, p.Root)).Append((T3Chats.ScratchKey, Tr("폴더 없이", "No folder"), (string?)Tr("빈 작업 공간(scratch)", "Empty scratch workspace"))).ToArray();
        var where = new Dropdown(places, project ?? T3Chats.ScratchKey);
        where.Picked += id =>
        {
            project = id == T3Chats.ScratchKey ? null : id;
            PaintModels();
        };
        projectHost.Content = where;
        PaintModels();
        card.Children.Add(Field(Tr("프로젝트", "Project"), projectHost));
        card.Children.Add(Field(Tr("모델", "Model"), modelHost));

        var extraHint = Theme.T(Tr("이어서 할 일 (적지 않아도 됩니다)", "What to do next (optional)"), 13, Theme.P.TextFaint, Theme.Regular, false);
        extraHint.IsHitTestVisible = false;
        extraHint.VerticalAlignment = VerticalAlignment.Top;
        extra.TextChanged += (_, _) => extraHint.Visibility = extra.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var extraGrid = new Grid();
        extraGrid.Children.Add(extraHint);
        extraGrid.Children.Add(extra);
        var well = new SmoothBorder { Background = Theme.P.Well, BorderBrush = Theme.P.Line, BorderThickness = new Thickness(1), CornerRadius = Radii.Card(8), Padding = new Thickness(12, 9, 12, 9), Child = extraGrid, Cursor = Cursors.IBeam };
        well.MouseLeftButtonDown += (_, _) => extra.Focus();
        card.Children.Add(Field(Tr("덧붙일 말", "Add a note"), well));

        var error = Theme.T("", 12, Theme.P.Warn, Theme.Regular, false);
        error.TextWrapping = TextWrapping.Wrap;
        error.Visibility = Visibility.Collapsed;
        error.Margin = new Thickness(0, 0, 0, 10);
        card.Children.Add(error);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        buttons.Children.Add(GhostButton(null, Tr("취소", "Cancel"), CloseHandoff));
        var goWords = Theme.T(Tr("새 스레드 만들기", "Start thread"), 12, Theme.P.Solid, Theme.Semi, false);
        goWords.VerticalAlignment = VerticalAlignment.Center;
        var go = new SmoothBorder { Height = 30, CornerRadius = Radii.Control(8, 30), Padding = new Thickness(14, 0, 14, 0), Margin = new Thickness(8, 0, 0, 0), Background = Theme.P.Text, Child = goWords, Cursor = Cursors.Hand, ToolTip = "Ctrl+Enter" };
        async void Go()
        {
            if (going || t3Menu is { Applying: true } or { IsOpen: true } || AiModels.T3Parts(choice.Model) is null) return;
            going = true;
            goWords.Text = Tr("만드는 중…", "Starting…");
            go.Opacity = 0.6;
            error.Visibility = Visibility.Collapsed;
            var (chat, id, why) = await T3.Handoff(from, project, choice.Model, extra.Text.Trim(), destination.Options);
            if (!ReferenceEquals(handoff, sheet)) return; // this card was closed meanwhile (취소, Esc): another card or none is open
            if (id is null)
            {
                going = false;
                goWords.Text = Tr("새 스레드 만들기", "Start thread");
                go.Opacity = 1;
                error.Text = T3Chats.ManageNote(new T3Agent.Sent(false, why));
                error.Visibility = Visibility.Visible;
                return;
            }
            host.Chats.HandedOff(from, id, project, chat.Title);
            CloseHandoff();
            Open(chat);
        }
        go.MouseLeftButtonUp += (_, e) =>
        {
            Go();
            e.Handled = true;
        };
        buttons.Children.Add(go);
        card.Children.Add(buttons);

        var box = new SmoothBorder
        {
            Width = 460,
            Background = Theme.P.Popup,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Card(12),
            Padding = new Thickness(22, 20, 22, 18),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Child = card,
        };
        var scrim = new SmoothBorder { Background = Theme.P.Solid, Opacity = 0.72 };
        scrim.MouseLeftButtonUp += (_, e) =>
        {
            CloseHandoff();
            e.Handled = true;
        };
        handoff = sheet;
        handoff.Children.Add(scrim);
        handoff.Children.Add(box);
        handoff.PreviewKeyDown += (_, e) =>
        {
            if (t3Menu is { IsOpen: true })
            {
                e.Handled = t3Menu.HandleKey(e.Key, Keyboard.Modifiers);
                return;
            }
            if (e.Key == Key.Escape && !where.IsOpen)
            {
                CloseHandoff();
                e.Handled = true;
            }
            else if (e.Key == Key.Enter && (Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                Go();
                e.Handled = true;
            }
        };
        Grid.SetColumnSpan(handoff, 3);
        root.Children.Add(handoff);
        _ = Dispatcher.BeginInvoke(() => { extra.Focus(); }, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private static StackPanel Field(string label, FrameworkElement control)
    {
        var sp = new StackPanel { Margin = new Thickness(0, 0, 0, 14) };
        var t = Theme.T(label, 12, Theme.P.TextDim, Theme.Regular, false);
        t.Margin = new Thickness(0, 0, 0, 6);
        sp.Children.Add(t);
        sp.Children.Add(control);
        return sp;
    }

    private void CloseHandoff()
    {
        if (handoff is null) return;
        root.Children.Remove(handoff);
        handoff = null;
        t3Menu?.Cancel();
        input.Focus();
    }

    /// The line under a conversation that went on in T3: its thread opens here (a row made from what the line keeps when
    /// T3's list hasn't read it).
    private void OpenHandoff(ChatHandoff h)
    {
        var row = T3.Rows.Find(r => r.Id == h.ThreadId) ?? new T3Row(h.ThreadId, h.ProjectId, h.Title, "idle", "", "", DateTime.UtcNow, false, 0);
        Open(T3.Chat(row));
    }

    /// QA: the card as it opens over the open conversation.
    public Task HandoffForQa(bool open)
    {
        if (open) StartHandoff();
        else CloseHandoff();
        return Task.CompletedTask;
    }
}
