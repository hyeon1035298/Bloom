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

    public void SendChat()
    {
        if (thread is null) return;
        string text = FoldedLines.Unfold(box.Text).Trim();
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
        host.Chats.Send(owner, text, page?.text is { } t ? ClipText(t, 15000) : null, page?.title, image, files, quick: true, note: message =>
        {
            if (!IsShowing || Mode != App.Mode.Chat || !ReferenceEquals(thread, owner)) return;
            UpdateChrome();
            ShowToast(message);
        });
        chat.Show(thread);
        UpdateChrome();
    }

    // ── 빠른 AI in the background ──────────────────────────────────────────────────────────────────
    // Esc leaves a running answer to finish on its own (■ 정지 or Ctrl+. stops it); the home's search line shows it until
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
                Notices.Result(ok, Tr("Bloom · 빠른 AI", "Bloom · Quick AI"), ok ? Tr("답변 완료", "Reply ready") : Tr("응답 없음 · 다시 보내세요", "No response. Send again."),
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
        string draft = FoldedLines.Unfold(box.Text);
        attachedFiles.Clear();
        chat.ShowPending(attachedFiles, Unattach);
        suppressText = true;
        box.Clear();
        suppressText = false;
        host.OpenChatWindow(thread ?? host.Chats.New(), draft, files);
    }

    /// A conversation was deleted (here or in the chat window): it isn't shown any longer.
    public void Forget(ChatThread t)
    {
        if (!ReferenceEquals(t, thread)) return;
        if (Mode == App.Mode.Chat) ShowChat(host.Chats.New());
        else thread = null;
    }

    /// Ctrl+L: the conversations as a list in the launcher.
    public void ShowThreads() => Go(App.Mode.Threads);

    private string CurrentModel => Ai.AiModels.Normalize(thread?.Model ?? Ai.AiModels.DefaultModel());
    private T3ModelMenu? t3Menu;

    /// Both sources use the same popup; browsing Bloom's models never opens a T3 connection.
    public void PickModel()
    {
        if (t3Menu is { IsOpen: true }) { t3Menu.Cancel(); return; }
        if (t3Menu?.Applying == true) return;
        string cur = CurrentModel;
        var owner = thread;
        if (owner is null && AiModels.IsT3(cur)) return;
        var t = owner ?? new ChatThread { Model = cur };
        actions.Close();
        bool Current() => IsShowing && Mode == App.Mode.Chat && ReferenceEquals(owner, thread);
        if (AiModels.IsT3(cur))
        {
            t3Menu = new T3ModelMenu(host.Chats.T3, t, quick: true, () => Current() && T3Session.On,
                ShowToast, UpdateChrome, FocusBox);
        }
        else
        {
            t3Menu = new T3ModelMenu(host.Chats.T3, t, quick: true, () => Current() && CurrentModel == cur,
                ShowToast, UpdateChrome, FocusBox)
            {
                ApplyLocal = (model, level, speed) =>
                {
                    Chats.ChooseLocal(owner, model, level, speed);
                    if (owner is not null) host.Chats.PreStart(owner);
                    string effort = Ai.AiModels.HasEffort(model) ? " · " + T3ModelMenu.LevelName(owner is null ? Ai.AiModels.DefaultEffort(model) : Chats.EffortOf(owner)) : "";
                    ShowToast(Ai.AiModels.Who(model) + T3ModelMenu.SpeedLabel(owner) + effort);
                },
            };
        }
        t3Menu.Ended += menu => { if (ReferenceEquals(t3Menu, menu)) t3Menu = null; };
        _ = t3Menu.Open(hint);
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
        if (thread is not null && Mode == App.Mode.Chat) host.Chats.PreStart(thread);
        string level = Ai.AiModels.HasEffort(model) ? " · " + T3ModelMenu.LevelName(thread is null ? Ai.AiModels.DefaultEffort(model) : Chats.EffortOf(thread)) : "";
        ShowToast(Ai.AiModels.Who(model) + T3ModelMenu.SpeedLabel(thread) + level);
        UpdateChrome();
    }

    /// Ctrl+E: the model's levels in turn (Claude 끔 = thinking off … 최대; ChatGPT 낮음 … 울트라).
    public void CycleEffort()
    {
        string model = CurrentModel;
        if (Ai.AiModels.IsT3(model)) { PickModel(); return; }
        if (!Ai.AiModels.HasEffort(model))
        {
            ShowToast(Tr("이 모델은 생각 수준을 지원하지 않습니다.", "This model does not support thinking levels."));
            return;
        }
        string now = thread is null ? Ai.AiModels.DefaultEffort(model) : Chats.EffortOf(thread);
        SetEffort(Ai.AiModels.Next(Ai.AiModels.Efforts(model), now));
    }

    private void SetEffort(string level)
    {
        Chats.SetEffort(thread, level);
        if (thread is not null && Mode == App.Mode.Chat) host.Chats.PreStart(thread);
        ShowToast(Tr($"생각 수준: {T3ModelMenu.LevelName(level)}", $"Thinking effort: {T3ModelMenu.LevelName(level)}"));
        UpdateChrome();
    }
}
