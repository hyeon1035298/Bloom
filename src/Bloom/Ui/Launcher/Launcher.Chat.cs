using System.Linq;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// The chat view's side: sending, the model and the thinking level.
internal sealed partial class Launcher
{
    private void CatalogUpdated()
    {
        if (Dispatcher.HasShutdownStarted) return;
        Dispatcher.BeginInvoke(() =>
        {
            if (!IsShowing) return;
            UpdateChrome();
            t3Menu?.RefreshLocal();
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private string? quickTypedFor;

    /// As much of a text that comes with a question goes along with it.
    private const int PageMost = 15000;

    private string QuickText => InComposer ? box.Text : FoldedLines.Unfold(box.Text);

    public void SendChat()
    {
        if (thread is null) return;
        string text = QuickText.Trim();
        string? image = attachedImage;
        if (text.Length == 0) text = ChatAttach.DefaultText(image is not null, attachedFiles.Count > 0);
        if (text.Length == 0 || thread.Busy) return;
        if (T3Chats.ReplyChanged(thread, ref quickTypedFor))
        {
            ShowToast(T3Chats.QuestionChanged);
            return;
        }
        if ((image is not null || attachedFiles.Count > 0) && T3Chats.QuestionId(thread) is not null)
        {
            ShowToast(T3Chats.AnswerFirst);
            return;
        }
        var page = attachment;
        var files = attachedFiles.ToList();
        attachment = null;
        attachedImage = null;
        attachedFiles.Clear();
        chat.ShowPending(attachedFiles, Unattach);
        suppressText = true;
        box.Clear();
        quickTypedFor = null;
        suppressText = false;
        var owner = thread;
        host.Chats.Send(owner, text, page?.text is { } t ? ClipText(t, PageMost) : null, page?.title, image, files, quick: true, note: message =>
        {
            if (!IsShowing || Mode != App.Mode.Chat || !ReferenceEquals(thread, owner)) return;
            UpdateChrome();
            ShowToast(message);
        });
        chat.Show(thread);
        UpdateChrome();
    }

    // ── 빠른 AI in the background ──────────────────────────────────────────────────────────────────
    // Esc leaves a running answer to finish on its own (■ 답변 중지 or Ctrl+. stops it); the home's search line shows it until
    // it is looked at, Tab goes back to it, and a corner card says when it finished while Bloom was out of sight.
    private bool quickBusy, quickUnseen;

    /// The quick chat's conversation runs, or has an answer not looked at yet, while another view is open.
    private bool QuickPending => thread is not null && (thread.Busy || quickUnseen) && Mode != App.Mode.Chat;

    public void StopChat()
    {
        if (thread is { Busy: true } t) host.Chats.Stop(t);
    }

    /// Each update of the quick chat's conversation, in any view: only a start or an end changes anything.
    private void QuickChanged(ChatThread t)
    {
        if (t.Busy == quickBusy) return;
        quickBusy = t.Busy;
        if (!quickBusy && (Mode != App.Mode.Chat || !IsShowing))
        {
            quickUnseen = true;
            if (!IsShowing || !IsActive)
            {
                bool ok = t.Messages.LastOrDefault()?.Error != true;
                Notices.Result(ok, Tr("Bloom 빠른 AI", "Bloom Quick AI"), ok ? Tr("답변 완료", "Reply ready") : Tr("응답이 없습니다. 다시 보내세요", "No response. Send again"),
                    ClipText(t.Title, 40), Tr("AI 채팅 열기", "Open AI Chat"), () => host.OpenChat(t));
            }
        }
        if (Mode != App.Mode.Chat && IsShowing) UpdateChrome(); // the home's chip
    }

    void IChatHost.ShowChat(ChatThread t) => ShowChat(t);

    void IChatHost.FocusComposer() => FocusBox();

    /// Ctrl+Shift+O: this conversation in the AI chat window, with what was typed and attached so far.
    public void OpenInWindow()
    {
        var files = attachedFiles.ToList();
        // the window's composer holds files only: the screen's picture and a text that came with the question go as one each
        if (attachment is { } page)
        {
            if (ChatAttach.FromText(page.title, ClipText(page.text, PageMost)) is not { } saved)
            {
                ShowToast(Tr("파일을 저장하지 못했습니다", "Could not save the file"));
                return;
            }
            files.Insert(0, saved);
        }
        bool pictured = attachedImage is not null;
        if (attachedImage is { } image) files.Insert(0, image);
        string draft = QuickText;
        attachment = null;
        attachedImage = null;
        attachedFiles.Clear();
        chat.ShowPending(attachedFiles, Unattach);
        suppressText = true;
        box.Clear();
        quickTypedFor = null;
        suppressText = false;
        if (pictured && thread is not null) chat.Show(thread); // a new chat's page shows the picture
        UpdateChrome();
        host.OpenChatWindow(thread ?? host.Chats.New(), draft, files);
    }

    /// A conversation was deleted (here or in the chat window): it isn't shown any longer.
    public void Forget(ChatThread t)
    {
        PastDeleted();
        if (!ReferenceEquals(t, thread)) return;
        if (Mode == App.Mode.Chat) ShowChat(host.Chats.New());
        else thread = null;
    }

    /// Ctrl+L: the earlier conversations, in the panel at the window's edge (Launcher.PastChats.cs).
    public void ShowThreads() => OpenPast();

    private string CurrentModel => Ai.AiModels.Normalize(thread?.Model ?? Ai.AiModels.DefaultModel());

    /// Both sources use the same popup; browsing Bloom's models never opens a T3 connection.
    public void PickModel()
    {
        if (t3Menu is { IsOpen: true }) { t3Menu.Cancel(); return; }
        if (t3Menu?.Applying == true) return;
        string cur = CurrentModel;
        var owner = thread;
        if (owner is null && AiModels.IsT3(cur)) return;
        if (AiModels.IsT3(cur) && (T3Session.OffReason ?? (host.Chats.T3.Present ? null : T3Session.UnreachedNote)) is { } why)
        {
            ShowToast(why);
            return;
        }
        var t = owner ?? new ChatThread { Model = cur };
        actions.Close();
        folderMenu?.Close();
        t3Menu = ModelMenu(owner, t, cur);
        t3Menu.Hidden += PickersChanged;
        t3Menu.Ended += menu => { if (ReferenceEquals(t3Menu, menu)) t3Menu = null; };
        _ = t3Menu.Open(UnderItsChip(PickerKind.Model));
        PickersChanged();
    }

    /// Ctrl+Shift+M: Claude → ChatGPT → omp (when it is on this PC), each side with the model last used there.
    public void SwitchProvider()
    {
        if (Ai.AiModels.IsT3(CurrentModel)) PickModel();
        else SetModel(Ai.AiModels.NextSide(CurrentModel));
    }

    /// The conversation goes on with this model from the next message; it also becomes the default.
    public void SetModel(string model)
    {
        Chats.SetModel(thread, model);
        SayChosen(thread, model);
        UpdateChrome();
    }

    /// `model` was chosen for the conversation (null: for the next new one): it starts ahead on it, and the choice is said.
    private void SayChosen(ChatThread? of, string model)
    {
        if (of is not null && Mode == App.Mode.Chat) host.Chats.Chosen(of);
        var account = Ai.ChatSides.AccountFor(of, model);
        string? level = Ai.AiModels.HasEffort(model, account) ? of is null ? Ai.AiModels.DefaultEffort(model) : Chats.EffortOf(of) : null;
        ShowToast(AiModels.WithLevel(AiModels.Who(model, account) + T3ModelMenu.SpeedLabel(of), level));
    }

    /// Ctrl+E: the model's levels in turn (Claude 끔 = thinking off … 최대; ChatGPT 낮음 … 울트라).
    public void CycleEffort()
    {
        string model = CurrentModel;
        if (Ai.AiModels.IsT3(model)) { PickModel(); return; }
        var account = Ai.ChatSides.AccountFor(thread, model);
        if (!Ai.AiModels.HasEffort(model, account))
        {
            ShowToast(Tr("이 모델은 생각 수준을 지원하지 않습니다.", "This model does not support thinking levels."));
            return;
        }
        string now = thread is null ? Ai.AiModels.DefaultEffort(model) : Chats.EffortOf(thread);
        SetEffort(Ai.AiModels.Next(Ai.AiModels.Efforts(model, account), now));
    }

    private void SetEffort(string level)
    {
        Chats.SetEffort(thread, level);
        if (thread is not null && Mode == App.Mode.Chat) host.Chats.Chosen(thread);
        ShowToast(Tr($"생각 수준: {AiModels.EffortName(level)}", $"Thinking effort: {AiModels.EffortName(level)}"));
        UpdateChrome();
    }
}
