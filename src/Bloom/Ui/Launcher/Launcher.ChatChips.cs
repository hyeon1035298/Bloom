using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// Quick AI's two chips at the right of the search line, the folder (only while T3 runs the chats) and the model with its
/// thinking level, and the pickers they open under them. The conversation behind an open picker steps back (Veil).
internal sealed partial class Launcher
{
    /// From a chip to the picker under it.
    private const double UnderChip = 7;

    private T3ModelMenu? t3Menu;
    private FolderMenu? folderMenu;
    private ChatThread? folderReadFor;

    private PickerKind OpenPicker => t3Menu is { IsOpen: true } ? PickerKind.Model : folderMenu is { IsOpen: true } ? PickerKind.Folder : PickerKind.None;

    /// What the chips say now; none of it while an answer is being written, when ■ 중지 stands in their place.
    private HintKey ChatHint(string lang, bool busy)
    {
        var live = thread is not null && host.Chats.IsLive(thread) ? thread : null;
        if (busy) return new(Mode.Chat, lang, true, Thread: live);
        string model = CurrentModel;
        var (name, level) = T3ModelMenu.ChipWords(host.Chats.T3, thread, model);
        return new(Mode.Chat, lang, false, name, live, AiMark.KindOf(model), level, FolderWords(), thread is not null && T3Chats.IsDraft(thread), OpenPicker);
    }

    /// The folder the conversation works in; null where there is none to say (Bloom's own CLIs run it).
    private string? FolderWords()
    {
        if (thread is not { } t || !AiModels.IsT3(CurrentModel) || !T3Session.On || !host.Chats.T3.Present) return null;
        string name = FolderMenu.NameOf(host.Chats.T3, t);
        if (name.Length > 0) return name;
        _ = ReadFolder(t);
        return T3Chats.IsDraft(t) ? Tr("폴더", "Folder") : null;
    }

    /// The folder a new chat would take comes with T3's answer, asked once a chat (sending asks for the same).
    private async Task ReadFolder(ChatThread t)
    {
        if (ReferenceEquals(folderReadFor, t)) return;
        folderReadFor = t;
        try
        {
            if (!await host.Chats.T3.EnsureProjects() || !ReferenceEquals(t, thread)) return;
        }
        catch (System.OperationCanceledException)
        {
            return;
        }
        host.Chats.T3.SyncDraft(t);
        HoldFolder();
        if (Mode == Mode.Chat && IsShowing) UpdateChrome();
    }

    /// With something typed or attached, the folder the chip names stays the one it is sent to: T3's list read again
    /// before the send may name another one as the last used.
    private void HoldFolder()
    {
        if (thread is { } t && Mode == Mode.Chat && (box.Text.Length > 0 || attachedFiles.Count > 0 || attachedImage is not null || attachment is not null))
            host.Chats.T3.HoldProject(t);
    }

    private Panel QuickPicks => InComposer ? quickPicks : hint;

    private void ChatChips(HintKey k)
    {
        void AddPick(PickChip pick)
        {
            if (InComposer)
            {
                TutorialParts.TabStop(pick, Radii.Grown(pick.CornerRadius, 2));
                if (content.ActualWidth < QuickLevelRoom) PickChip.Shorten(pick, double.PositiveInfinity, level: false);
            }
            QuickPicks.Children.Add(pick);
        }

        if (k.Folder is { } folder)
        {
            string tip = Tr("T3에서 작업할 폴더", "Folder to work in with T3") + "\n" + folder;
            if (k.Draft)
            {
                var place = PickChip.Folder(folder, PickFolder, inBox: InComposer);
                place.Held = k.Open == PickerKind.Folder;
                place.ToolTip = tip;
                place.Margin = new Thickness(0, 0, HeadChip.Gap, 0);
                AddPick(place);
            }
            else QuickPicks.Children.Add(PickChip.Fixed(Theme.Glyph(G.Folder, 13, Theme.P.TextDim), folder, tip, inBox: InComposer));
        }
        var model = PickChip.Model(k.Ai, k.Label ?? "", k.Level, PickModel, inBox: InComposer);
        model.Held = k.Open == PickerKind.Model;
        // a narrow field shows less of the name and the level (FitField)
        model.ToolTip = $"{k.Label} {k.Level}".TrimEnd() + "\n" + Tr("모델과 생각 수준 (Ctrl+M, Ctrl+E, Ctrl+Shift+M AI 전환)", "Model and thinking level (Ctrl+M, Ctrl+E, Ctrl+Shift+M switch AI)");
        AddPick(model);
    }

    /// The model picker of the conversation `t` (`owner`: the one shown, null before a first one), T3's models while T3
    /// runs `cur`, else Bloom's own.
    private T3ModelMenu ModelMenu(ChatThread? owner, ChatThread t, string cur)
    {
        bool Current() => IsShowing && Mode == Mode.Chat && ReferenceEquals(owner, thread);
        if (AiModels.IsT3(cur))
            return new T3ModelMenu(host.Chats.T3, t, quick: true, () => Current() && T3Session.On, ShowToast, () =>
            {
                UpdateChrome();
                PaintNewChat();
            }, FocusBox);
        return new T3ModelMenu(host.Chats.T3, t, quick: true, () => Current() && CurrentModel == cur, ShowToast, UpdateChrome, FocusBox)
        {
            ApplyLocal = (model, level, speed) =>
            {
                Chats.ChooseLocal(owner, model, level, speed);
                SayChosen(owner, model);
            },
            AddTools = host.InstallTools,
        };
    }

    private FolderMenu FoldersOf(ChatThread t)
    {
        var t3 = host.Chats.T3;
        return new FolderMenu(t3, () => t3.ProjectKey(t),
            () => IsShowing && Mode == Mode.Chat && ReferenceEquals(t, thread) && T3Chats.IsDraft(t) && T3Session.On,
            project =>
            {
                t3.Pick(t, project);
                UpdateChrome();
            }, FocusBox);
    }

    /// The folder of a new chat, T3's projects.
    public void PickFolder()
    {
        if (folderMenu is { IsOpen: true } open)
        {
            open.Close();
            return;
        }
        if (thread is not { } t || !T3Chats.IsDraft(t)) return;
        actions.Close();
        t3Menu?.Cancel();
        folderMenu = FoldersOf(t);
        folderMenu.Ended += _ => PickersChanged();
        _ = folderMenu.Open(UnderItsChip(PickerKind.Folder));
        PickersChanged();
    }

    /// The menu opens toward the conversation from either end of the window.
    private PickerPlace UnderItsChip(PickerKind kind) =>
        PickerPlace.Under(QuickPicks, QuickPicks.Children.OfType<PickChip>().FirstOrDefault(c => c.Tag is PickerKind k && k == kind), UnderChip) with { Above = InComposer };

    private void ClosePickers()
    {
        t3Menu?.Cancel();
        folderMenu?.Close();
    }

    /// A key pressed while a picker is open is the picker's: whether one was.
    private bool PickerKey(KeyEventArgs e, Key key)
    {
        if (OpenPicker == PickerKind.None) return false;
        e.Handled = t3Menu is { IsOpen: true } models ? models.HandleKey(key, Keyboard.Modifiers) : folderMenu!.HandleKey(key, Keyboard.Modifiers);
        return true;
    }

    /// A picker opened or closed: its chip stays lit meanwhile and the conversation behind it steps back.
    private void PickersChanged()
    {
        VeilChat(OpenPicker);
        if (Mode == Mode.Chat) UpdateChrome();
    }

    private void VeilChat(PickerKind open) => Veil.Set(chat, open != PickerKind.None);

    /// QA: quick AI with the picker as it stands open, drawn into one picture; no popup shows on the screen.
    internal async Task CapturePickerForQa(PickerKind kind, string file)
    {
        if (thread is not { } t) return;
        VeilChat(kind);
        foreach (var chip in QuickPicks.Children.OfType<PickChip>()) chip.Held = chip.Tag is PickerKind k && k == kind;
        var card = kind == PickerKind.Model ? await ModelMenu(t, t, CurrentModel).CardForQa() : FoldersOf(t).Build();
        Shots.SaveWith(frame, card, UnderItsChip(kind), file);
        PickersChanged();
    }
}
