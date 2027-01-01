using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Core;

namespace Bloom.Ui;

/// T3에서 이어 하기: a Bloom conversation carried into a new T3 thread. A panel over the window (HandoffPanel) asks where
/// (a T3 project or 폴더 없이), on which model (by default the closest to the chat's own, T3Chats.HandoffModel) and what
/// to add, with the composer's own chips and pickers; the thread starts with the whole conversation (T3Chats.Handoff)
/// and opens at once. The conversation stays, with a line that leads to the thread.
internal sealed partial class ChatWindow
{
    /// The panel's pickers cover the edge of the box their chips are in.
    private const double HandoffPickerGap = -7;

    private HandoffPanel? handoff;
    private Action? handoffChips; // draws the panel's chips anew
    private Func<PickerKind, Task<SmoothBorder>>? handoffPicker; // QA: a picker's card without its popup

    private async void StartHandoff()
    {
        if (handoff is not null || !T3.Present || thread.T3 is not null || thread.Messages.Count == 0) return;
        var from = thread;
        picker.Close();
        menu.Close();
        ClosePickers();
        var catalog = await T3.Capabilities(fresh: true);
        if (!ReferenceEquals(from, thread) || handoff is not null) return;
        if (catalog is null)
        {
            ShowToast(T3Session.UnreachedNote);
            return;
        }

        string? project = Settings.Current.T3Project is { } last && last != T3Chats.ScratchKey && T3.Projects.Any(p => p.Id == last) ? last : T3.Projects.FirstOrDefault()?.Id;
        var destination = new T3Ref();
        var choice = new ChatThread { T3 = destination };
        bool going = false;
        HandoffPanel panel = null!;
        panel = new HandoffPanel(CloseHandoff, Go);

        bool Here() => IsVisible && ReferenceEquals(handoff, panel) && ReferenceEquals(thread, from) && !going;
        string? ProjectModel() => T3.Projects.FirstOrDefault(p => p.Id == project) is { Instance: { Length: > 0 } i, Model: { Length: > 0 } m } ? AiModels.T3(i, m) : null;

        void PaintChoice()
        {
            destination.ProjectId = project;
            destination.Scratch = project is null;
            choice.T3ProjectKey = project ?? T3Chats.ScratchKey;
            if (!choice.T3ModelPicked) choice.Model = T3Chats.HandoffModel(from.Model, T3.Models(), ProjectModel()) ?? AiModels.T3Unset;
            string place = FolderMenu.NameOf(T3, choice);
            var folder = PickChip.Folder(place, OpenFolders, inBox: true);
            folder.Held = litPicker == PickerKind.Folder;
            folder.ToolTip = place + (T3.Projects.FirstOrDefault(p => p.Id == project)?.Root is { } root ? "\n" + root : "");
            panel.SetChips(folder, ModelChoice());
        }

        FrameworkElement ModelChoice()
        {
            if (AiModels.T3Parts(choice.Model) is not { } parts)
            {
                var none = Theme.T(Tr("T3에 고를 수 있는 모델이 없습니다", "No models available in T3"), TextSize.Aside, Theme.P.Warn, Theme.Regular, false);
                none.VerticalAlignment = VerticalAlignment.Center;
                return none;
            }
            var (name, level) = T3ModelMenu.ChipWords(T3, choice, choice.Model);
            var chip = PickChip.Model(AiMark.KindOf(choice.Model), name, level, OpenModels, inBox: true);
            chip.Held = litPicker == PickerKind.Model;
            chip.ToolTip = (T3.Catalog?.Instance(parts.Instance)?.Name ?? parts.Instance) + "\n" + T3.ModelLabel(choice.Model);
            return chip;
        }

        PickerPlace UnderChips() => new(panel.Box, Gap: HandoffPickerGap);

        FolderMenu Folders() => new(T3, () => project ?? T3Chats.ScratchKey, Here, id =>
        {
            project = id;
            PaintChoice();
        }, panel.Focus);

        // what the picker has to say stands in the panel: a toast would be behind it, blurred
        T3ModelMenu Models() => new(T3, choice, quick: false, Here, why => panel.Working(false, why), PaintChoice, panel.Focus, handoff: true);

        void OpenFolders()
        {
            if (going || folderMenu is { IsOpen: true }) return;
            folderMenu = Folders();
            folderMenu.Ended += _ => PickersChanged();
            _ = folderMenu.Open(UnderChips());
            PickersChanged();
        }

        void OpenModels()
        {
            if (going || t3Menu is { Applying: true } or { IsOpen: true }) return;
            t3Menu = Models();
            t3Menu.Hidden += PickersChanged;
            t3Menu.Ended += menu =>
            {
                if (ReferenceEquals(t3Menu, menu)) t3Menu = null;
            };
            _ = t3Menu.Open(UnderChips());
            PickersChanged();
        }

        async void Go()
        {
            if (going || t3Menu is { Applying: true } || OpenPicker != PickerKind.None || AiModels.T3Parts(choice.Model) is null) return;
            going = true;
            panel.Working(true);
            var (chat, id, why) = await T3.Handoff(from, project, choice.Model, panel.Words, destination.Options);
            if (!ReferenceEquals(handoff, panel)) return; // the panel was closed meanwhile (취소, Esc): another one or none is open
            if (id is null)
            {
                going = false;
                panel.Working(false, T3Chats.ManageNote(new T3Agent.Sent(false, why)));
                return;
            }
            host.Chats.HandedOff(from, id, project, chat.Title);
            CloseHandoff();
            Open(chat);
        }

        panel.PreviewKeyDown += (_, e) =>
        {
            if (App.Hotkeys.AltGr(Keyboard.Modifiers)) return;
            Key key = e.Key == Key.System ? e.SystemKey : e.Key;
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
            if (PickerKey(e, key)) return;
            if (key == Key.Escape) CloseHandoff();
            else if (key == Key.Enter && ctrl) Go();
            else if (key == Key.M && ctrl) OpenModels();
            else return;
            e.Handled = true;
        };
        PaintChoice();
        handoff = panel;
        handoffChips = PaintChoice;
        handoffPicker = async kind => kind == PickerKind.Model ? await Models().CardForQa() : Folders().Build();
        VeilWindow(true);
        Grid.SetColumnSpan(panel, root.ColumnDefinitions.Count);
        root.Children.Add(panel);
        _ = Dispatcher.BeginInvoke(panel.Focus, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    private void CloseHandoff()
    {
        if (handoff is null) return;
        root.Children.Remove(handoff);
        handoff = null;
        handoffChips = null;
        handoffPicker = null;
        VeilWindow(false);
        ClosePickers();
        input.Focus();
    }

    /// Everything in the window but the panel.
    private void VeilWindow(bool on)
    {
        foreach (UIElement part in root.Children)
            if (!ReferenceEquals(part, handoff)) Veil.SetBehindPanel(part, on);
    }

    /// The line under a conversation that went on in T3: its thread opens here (a row made from what the line keeps when
    /// T3's list hasn't read it).
    private void OpenHandoff(ChatHandoff h)
    {
        var row = T3.Rows.Find(r => r.Id == h.ThreadId) ?? new T3Row(h.ThreadId, h.ProjectId, h.Title, "idle", "", "", DateTime.UtcNow, false, 0);
        Open(T3.Chat(row));
    }

    /// QA: the panel as it opens over the open conversation.
    public Task HandoffForQa(bool open)
    {
        if (open) StartHandoff();
        else CloseHandoff();
        return Task.CompletedTask;
    }
}
