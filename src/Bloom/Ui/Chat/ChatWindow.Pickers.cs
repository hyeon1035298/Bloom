using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// The composer's two chips, the folder (only where T3 runs the chat) and the model with its thinking level, and the
/// pickers they open over the composer (under it on the new chat's page), so that what is being written stays in sight. A
/// conversation behind an open picker steps back (Veil).
internal sealed partial class ChatWindow
{
    /// Between two chips, and between the composer and the picker over it.
    private const double ChipGap = 6;
    private const double PickerGap = 8;

    private T3ModelMenu? t3Menu;
    private FolderMenu? folderMenu;
    private PickerKind litPicker; // the open picker, as the chips and the conversation behind it show it

    private PickerKind OpenPicker => t3Menu is { IsOpen: true } ? PickerKind.Model : folderMenu is { IsOpen: true } ? PickerKind.Folder : PickerKind.None;

    /// What the chips show, to tell a change: an answer being streamed asks for them many times a second.
    private string? chipsShown;

    /// The chips as the chat is: a new T3 chat's folder can be chosen, a started one only says it, with its permission
    /// mode (T3 keeps both); a view-only thread's model is only said too. Made again only when what they show changed.
    private void PaintChips()
    {
        string model = IsT3Chat ? thread.Model : AiModels.Normalize(thread.Model);
        bool started = IsT3Chat && !T3Chats.IsDraft(thread), chosen = !IsT3Chat || T3Allowed && thread.T3 is not { ViewOnly: true };
        var (folder, folderTip) = IsT3Chat ? FolderWords(started) : ("", "");
        var (name, level) = T3ModelMenu.ChipWords(T3, thread, model);
        string modelTip = !chosen ? T3Instance(model) ?? name
            : Tr("모델 (Ctrl+M)", "Model (Ctrl+M)") + "\n" + (IsT3Chat ? T3.ModelLabel(model) : AiModels.Name(model, ChatSides.AccountFor(thread, model))) +
                (T3ModelMenu.LevelTold(T3, thread, model) is { } its ? "\n" + Tr("생각 수준 (Ctrl+E)", "Thinking effort (Ctrl+E)") + "\n" + its : "");
        string shown = string.Join("\n", IsT3Chat, started, chosen, T3Allowed, folder, folderTip, model, name, level, modelTip, litPicker, UiStyle.Key, Theme.P.Dark);
        if (shown == chipsShown) return;
        chipsShown = shown;

        chips.Children.Clear();
        if (IsT3Chat) Add(FolderChip(folder, folderTip, started));
        if (chosen)
        {
            var chip = PickChip.Model(AiMark.KindOf(model), name, level, PickModel, inBox: true);
            chip.Held = litPicker == PickerKind.Model;
            chip.ToolTip = modelTip;
            Add(chip);
        }
        else Add(Settled(AiMark.Of(AiMark.KindOf(model)), name, modelTip));
        if (started)
        {
            string tip = FullAccess + "\n" + Tr("T3 권한 모드입니다. T3에서 바꿉니다", "T3 permission mode. Change it in T3");
            Add(PickChip.Fixed(null, FullAccess, tip, inBox: true));
        }

        void Add(FrameworkElement chip)
        {
            if (chips.Children.Count > 0) chip.Margin = new Thickness(chip.Margin.Left + ChipGap, 0, chip.Margin.Right, 0);
            chips.Children.Add(chip);
        }
    }

    /// The permission mode Bloom starts T3 threads in.
    private static string FullAccess => Tr("전체 접근", "Full access");

    /// What a started conversation only says.
    private static FrameworkElement Settled(FrameworkElement icon, string words, string tip) =>
        PickChip.Fixed(icon, words, tip, inBox: true);

    /// The name of the chat's folder, and its chip's tooltip, which also tells how T3 is doing and how a new thread starts.
    private (string Name, string Tip) FolderWords(bool started)
    {
        string folder = FolderMenu.NameOf(T3, thread);
        string path = T3.Projects.FirstOrDefault(p => p.Id == T3.ProjectKey(thread))?.Root ?? "";
        string state = T3Online switch
        {
            true => Tr("T3 연결됨", "Connected to T3"),
            false => Tr("T3 연결 끊김", "Disconnected from T3"),
            null => Tr("T3 연결 확인 중", "Checking the T3 connection"),
        };
        string tip = string.Join("\n", new[] { state, folder, path, !started ? Tr("전체 권한으로 시작합니다", "Starts with full access") : "" }.Where(x => x.Length > 0));
        return (folder.Length == 0 ? Tr("폴더", "Folder") : folder, tip); // none: T3 has not said which one yet
    }

    private FrameworkElement FolderChip(string folder, string tip, bool started)
    {
        if (started || !T3Allowed) return Settled(Theme.Glyph(G.Folder, 13, Theme.P.TextDim), folder, tip);
        var chip = PickChip.Folder(folder, PickFolder, inBox: true);
        chip.Held = litPicker == PickerKind.Folder;
        chip.ToolTip = tip;
        return chip;
    }

    /// The model, its thinking level and what else it can be set to (Ctrl+M).
    public void PickModel()
    {
        if (t3Menu is { IsOpen: true })
        {
            t3Menu.Cancel();
            return;
        }
        if (t3Menu?.Applying == true || checkingSend || thread.T3 is { ViewOnly: true }) return;
        picker.Close();
        folderMenu?.Close();
        t3Menu = ModelMenu();
        t3Menu.Hidden += PickersChanged;
        t3Menu.Ended += menu =>
        {
            if (ReferenceEquals(t3Menu, menu)) t3Menu = null;
        };
        _ = t3Menu.Open(OverComposer());
        PickersChanged();
    }

    /// The folder a new T3 chat works in.
    public void PickFolder()
    {
        if (folderMenu is { IsOpen: true } open)
        {
            open.Close();
            return;
        }
        if (!IsT3Chat || !T3Allowed || !T3Chats.IsDraft(thread) || checkingSend) return;
        picker.Close();
        t3Menu?.Cancel();
        folderMenu = FoldersOf(thread);
        folderMenu.Ended += _ => PickersChanged();
        _ = folderMenu.Open(OverComposer());
        PickersChanged();
    }

    /// Bloom's own models, or T3's for a chat T3 runs: the choice holds while this conversation is the one shown.
    private T3ModelMenu ModelMenu()
    {
        var t = thread;
        if (IsT3Chat)
            return new T3ModelMenu(T3, t, quick: false, () => IsVisible && ReferenceEquals(thread, t) && IsT3Chat && T3Allowed, ShowToast, Header, FocusComposer);
        string side = ChatSides.KeyOf(t);
        return new T3ModelMenu(T3, t, quick: false,
            () => IsVisible && ReferenceEquals(thread, t) && !IsT3Chat && side == ChatSides.KeyOf(t), ShowToast, Header, FocusComposer)
        {
            ApplyLocal = (model, level, speed) =>
            {
                Chats.ChooseLocal(t, model, level, speed);
                host.Chats.Chosen(t);
            },
            AddTools = host.InstallTools,
        };
    }

    private FolderMenu FoldersOf(ChatThread t) => new(T3, () => T3.ProjectKey(t),
        () => IsVisible && ReferenceEquals(thread, t) && T3Chats.IsDraft(t) && T3Allowed && !checkingSend,
        project =>
        {
            T3.Pick(t, project);
            Header();
        }, FocusComposer);

    /// Over the composer, where a conversation leaves room; under it on the new chat's page, about where its chips start.
    private PickerPlace OverComposer() => new(composerCard, Above: !fresh, Gap: PickerGap, Inset: fresh ? NewPickerInset : 0);

    private const double NewPickerInset = 13;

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

    private void PickersChanged() => ShowPicker(OpenPicker);

    /// A picker opened or closed: its chip stays lit meanwhile and the conversation behind it steps back.
    private void ShowPicker(PickerKind open)
    {
        if (litPicker == open) return;
        litPicker = open;
        if (handoffChips is { } panel)
        {
            panel(); // the panel's own chips; the window behind it is veiled already
            return;
        }
        Veil.Set(chat, open != PickerKind.None && !fresh); // the new page's picker is under the greeting, not over it
        PaintChips();
    }

    /// QA: the window with the picker as it stands open (the handoff panel's while that is open), drawn into one
    /// picture; no popup shows on the screen.
    internal async Task CapturePickerForQa(PickerKind kind, string file, bool favorites = false)
    {
        ShowPicker(kind);
        var card = handoffPicker is { } own ? await own(kind) : kind == PickerKind.Model ? await ModelMenu().CardForQa(favorites) : FoldersOf(thread).Build();
        Shots.SaveWith(root, card, handoff is { } panel ? new(panel.Box, Gap: HandoffPickerGap) : OverComposer(), file);
        ShowPicker(PickerKind.None);
    }
}
