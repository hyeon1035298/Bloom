using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.OpenUi;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// One live card's program drawn as Bloom controls, for any owner (a card on the canvas, a bubble in the AI chat, a
/// draft card): fed an OpenUiSession (Show), it draws the session's evaluated tree and never evaluates an expression
/// itself. Input goes back through the session: a check box, a chip and a slider write at once, a text box 400 ms after
/// the last key or when it loses the focus, and each write raises StateWritten with the session's persistable state
/// (the owner stores it, one undo step on a board). A button's action runs through OpenUiSession.Trigger: @Set and
/// @Reset are one write, @OpenUrl and @CopyToClipboard go to the kit's shell, and a continue_conversation event is
/// raised as AgentAction for the owner to send. A session whose tree has the shape of the one shown updates the
/// controls in place, so a change from elsewhere never takes the box being typed in away; a new shape rebuilds and puts
/// what was being typed back on top. A preview (a program still coming) is drawn the same with every button locked and
/// takes no input. It is also the card's picture (IBoardUiPicture): a copy drawn off the screen.
internal sealed class LiveCardView : Border, IBoardUiPicture, IDisposable
{
    /// Typing is written this long after the last key.
    public const int TypingMs = 400;

    /// The custom action that puts its text on the clipboard (bloom-board's `actions`).
    private const string CopyAction = "CopyToClipboard";

    private readonly LiveCardKit kit;
    private readonly Border body = new();
    private readonly StackPanel status = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer typing;
    private readonly HashSet<string> opened = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> tabs = new(StringComparer.Ordinal);
    private readonly HashSet<string> touched = new(StringComparer.Ordinal);
    private readonly HashSet<string> submitted = new(StringComparer.Ordinal);
    private Func<string, ImageSource?>? image;
    private OpenUiSession? session;
    private LiveCardControls? controls;
    private string signature = "";
    private BoardUiActionState agent;
    private bool preview, sent, rebuilding, disposed;
    private int shown;

    /// `image`: the picture for a media URL the owner has stored (null: an empty frame).
    public LiveCardView(LiveCardKit kit, Func<string, ImageSource?>? image = null)
    {
        ArgumentNullException.ThrowIfNull(kit);
        this.kit = kit;
        this.image = image;
        Padding = new Thickness(12, 11, 12, 12);
        // no fill: a press on the blank parts and the text reaches what the view sits on (the board selects and drags)
        Background = null;
        status.Margin = new Thickness(0, 10, 0, 0);
        var stack = new StackPanel();
        stack.Children.Add(body);
        stack.Children.Add(status);
        Child = stack;
        typing = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TypingMs) };
        typing.Tick += OnTypingPaused;
    }

    /// A user's input changed the state: the session's whole persistable state (one write, one undo step for a board).
    public event Action<JsonObject>? StateWritten;

    /// A button sent a continue_conversation event.
    public event Action<OpenUiEvent>? AgentAction;

    /// The waiting line's Bloom AI에게 맡기기 was pressed.
    public event Action? HandToBoardAi;

    /// The view looks different now (a kept picture of it is out of date).
    public event Action? Changed;

    /// The session shown.
    public OpenUiSession? Session => session;

    /// True while the view shows a program still coming: drawn, but it takes no input.
    public bool IsPreview => preview;

    /// Where the card's agent action stands: Waiting shows AI 응답 대기 중 with Bloom AI에게 맡기기; Waiting and Running lock
    /// the agent buttons.
    public BoardUiActionState AgentState => agent;

    internal LiveCardKit Kit => kit;

    /// The box of an Input, a TextArea or a DatePicker shown now: by its $variable, field name, statement or component.
    internal LiveCardTextEntry? TextEntry(string name) => controls?.Text(name);

    /// Shows `next`: in place when its tree has the shape of the one shown, else built anew with the typing kept.
    /// `preview`: a program still coming (buttons locked, no input); a preview that becomes the real program of the same
    /// shape changes in place too. `redraw` builds anew anyway (the owner's pictures changed).
    public void Show(OpenUiSession next, bool preview = false, bool redraw = false)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (disposed) return;
        shown++;
        session = next;
        string shape = LiveCardControls.Signature(next);
        if (!redraw && controls is not null && shape == signature)
        {
            if (this.preview != preview) controls.SetPreview(preview);
            this.preview = preview;
            controls.Update(next);
        }
        else
        {
            this.preview = preview;
            Rebuild(shape);
        }
        body.IsHitTestVisible = !preview;
        Changed?.Invoke();
    }

    public void SetAgentState(BoardUiActionState next)
    {
        if (disposed || agent == next) return;
        agent = next;
        controls?.LockAgent(AgentLocked);
        SyncStatus();
        Changed?.Invoke();
    }

    /// The theme, the accent or the style changed: built again in it, the typing kept.
    public void Restyle()
    {
        if (disposed || session is null) return;
        Rebuild(signature);
        Changed?.Invoke();
    }

    /// Writes whatever is typed and not written yet (a window closing, a button about to run).
    public void Flush()
    {
        typing.Stop();
        if (controls is null) return;
        foreach (var entry in controls.Entries.ToList()) Commit(entry);
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        typing.Stop();
        typing.Tick -= OnTypingPaused;
        Unhook();
    }

    /// A second view of the same session with the typing put in, laid out off the screen at `size` and drawn.
    public ImageSource? Render(Size size, double scale)
    {
        if (disposed || session is null) return null;
        var copy = new LiveCardView(kit, image) { agent = agent, sent = sent };
        copy.opened.UnionWith(opened);
        copy.touched.UnionWith(touched);
        copy.submitted.UnionWith(submitted);
        foreach (var (key, value) in tabs) copy.tabs[key] = value;
        copy.Show(session, preview);
        if (controls is not null && copy.controls is { } drawn)
        {
            foreach (var entry in controls.Entries.Where(e => e.Dirty))
                drawn.Entries.FirstOrDefault(e => e.Key == entry.Key)?.Set(entry.Text);
        }
        try
        {
            return BoardUiLayer.Snapshot(copy, size, scale);
        }
        finally
        {
            copy.Dispose();
        }
    }

    /// The pictures of the owner that takes this view over (a draft's view becoming a card's).
    internal void UsePictures(Func<string, ImageSource?> pictures) => image = pictures;

    /// Lets go of every listener: the view changes owner (a draft's view taken by its card) or goes.
    internal void Unhook()
    {
        StateWritten = null;
        AgentAction = null;
        HandToBoardAi = null;
        Changed = null;
    }

    internal ImageSource? ImageFor(string url) => image?.Invoke(url);

    /// The agent buttons take no press while an earlier one is answered (Running) or waits for its answer (Waiting), so no
    /// plan runs half.
    internal bool AgentLocked => agent is BoardUiActionState.Running or BoardUiActionState.Waiting;

    // ── what the controls call ──────────────────────────────────────────────────────────────────

    /// A control's value written through the session by `write` (false: refused); `field` is the input's place, whose
    /// rules show from now on. A refused write is shown back as the state stands.
    internal bool Write(Func<OpenUiSession, bool> write, string? field)
    {
        ArgumentNullException.ThrowIfNull(write);
        if (disposed || preview || session is null) return false;
        if (field is not null) touched.Add(field);
        if (!write(session))
        {
            foreach (var error in session.Errors) Log.Write($"[live card] {error.Code}: {error.Message}");
            Show(session, preview);
            return false;
        }
        Written();
        return true;
    }

    /// A key in a box: written after a pause (a DatePicker waits for Enter or the focus to leave, as half a date is not
    /// one).
    internal void Typed(LiveCardTextEntry entry)
    {
        if (rebuilding || entry.Setting || disposed) return;
        entry.Dirty = true;
        entry.ShowProblem?.Invoke(null);
        typing.Stop();
        typing.Start();
        Changed?.Invoke();
    }

    /// The focus left a box, or Enter was pressed in a one-line one: its text is written now.
    internal void Done(LiveCardTextEntry entry)
    {
        if (rebuilding || disposed) return;
        Commit(entry);
    }

    /// A button pressed: the typing is written first; a button in a form runs only when every field of the form passes
    /// its rules (else the problems show); then its action runs in the session as the state stands. Its writes go to the
    /// owner, @OpenUrl and @CopyToClipboard to the kit's shell, a continue_conversation event to AgentAction (not while
    /// the board AI answers). `node`: the button's node as shown now (a write may have shown a new tree).
    internal void Press(Func<OpenUiNode> node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (disposed || preview || session is null) return;
        Flush();
        if (disposed || session is null) return;
        var pressed = node();
        if (pressed.FormName is { } form && session.ValidateForm(form).Count > 0)
        {
            submitted.Add(form);
            Show(session, preview);
            return;
        }
        var result = session.Trigger(pressed);
        foreach (var error in result.Errors) Log.Write($"[live card] {error.Code}: {error.Message}");
        if (result.Writes.Count > 0) Written();
        else Show(session, preview);
        foreach (var e in result.Events)
        {
            if (e.Type == OpenUiEvent.OpenUrl)
            {
                if (e.Params["url"] is JsonValue url && url.TryGetValue(out string? address) && BoardUiUrls.Link(address) is { } link) kit.Shell.OpenLink(link);
            }
            else if (e.Type == CopyAction)
            {
                if (e.Params["text"] is JsonValue text && text.TryGetValue(out string? words)) Copy(words);
            }
            else if (e.Type == OpenUiEvent.ContinueConversation && !AgentLocked)
            {
                AgentAction?.Invoke(e);
                sent = true;
                SyncStatus();
                Changed?.Invoke();
            }
        }
    }

    /// Puts `text` on the clipboard through the kit's shell (a ColorSwatch, @CopyToClipboard).
    internal void Copy(string text)
    {
        if (disposed || preview || text.Length == 0) return;
        if (!kit.Shell.Copy(text)) Log.Write("[live card] the clipboard refused a copy");
    }

    /// Whether the rules of the field stored at `field` show: once it was written, or its form's button was pressed.
    internal bool ShowsProblems(string field, string? form) => touched.Contains(field) || (form is not null && submitted.Contains(form));

    /// Opens or closes an accordion section in place.
    internal void Toggle(string section)
    {
        if (preview) return;
        if (!opened.Remove(section)) opened.Add(section);
        Restyle();
    }

    internal bool IsOpen(string section) => opened.Contains(section);

    internal string? TabOf(string tabsKey) => tabs.TryGetValue(tabsKey, out string? value) ? value : null;

    internal void SelectTab(string tabsKey, string value)
    {
        if (preview) return;
        tabs[tabsKey] = value;
        Restyle();
    }

    // ── inside ──────────────────────────────────────────────────────────────────────────────────

    /// The session's state went to the owner, and the sent note goes. An owner that stores the write shows it back
    /// (Show); one that does not leaves it to this view.
    private void Written()
    {
        if (disposed || session is null) return;
        sent = false;
        SyncStatus();
        int before = shown;
        StateWritten?.Invoke(session.PersistableState());
        if (shown == before && !disposed && session is not null) Show(session, preview);
    }

    private void Commit(LiveCardTextEntry entry)
    {
        if (!entry.Dirty) return;
        if (entry.Write is null)
        {
            entry.Dirty = false;
            return;
        }
        string? value = entry.Normalize is { } check ? check(entry.Text) : entry.Text;
        if (value is null) return; // the problem is shown under the box; the text stays to be fixed
        entry.Dirty = false;
        if (!entry.Write(value)) entry.ShowProblem?.Invoke(Tr("변경 내용을 저장하지 못했습니다. 다시 시도하세요.", "Could not save the change. Please try again."));
    }

    private void OnTypingPaused(object? sender, EventArgs e)
    {
        typing.Stop();
        if (controls is null) return;
        foreach (var entry in controls.Entries.ToList())
            if (entry.Normalize is null) Commit(entry);
    }

    /// Built anew from the session's tree; what was typed and not written goes back into the box of the same place, and
    /// the focus too when one of them had it.
    private void Rebuild(string shape)
    {
        var typed = controls?.Entries.Where(e => e.Dirty).Select(e => (e.Key, e.Text)).ToList() ?? [];
        string? focused = controls?.Entries.FirstOrDefault(e => e.Box.IsKeyboardFocusWithin)?.Key;
        rebuilding = true;
        try
        {
            var next = controls = new LiveCardControls(this, kit, preview);
            KeptFocus.Through(body, () => body.Child = session?.Root is { } root ? next.Build(root) : Failure(session));
            foreach (var (key, text) in typed) controls.Entries.FirstOrDefault(e => e.Key == key)?.Restore(text);
            if (focused is not null && controls.Entries.FirstOrDefault(e => e.Key == focused) is { } again)
            {
                again.Box.Focus();
                Keyboard.Focus(again.Box);
            }
        }
        finally
        {
            rebuilding = false;
        }
        controls.LockAgent(AgentLocked);
        signature = shape;
        SyncStatus();
        if (typed.Count > 0)
        {
            typing.Stop();
            typing.Start();
        }
    }

    /// A program that cannot be drawn says so; the first error (for the agent) is its tooltip. A preview says nothing
    /// (the program is still coming).
    private TextBlock? Failure(OpenUiSession? shown)
    {
        if (preview || shown?.Errors.FirstOrDefault(e => !e.IsWarning) is not { } error) return null; // an empty program: nothing yet
        var words = BoardPanelKit.Wrapped(Tr("라이브 카드를 표시할 수 없습니다.", "This live card cannot be shown."), LiveCardControls.CaptionSize, Theme.P.TextFaint, keepWords: true);
        words.ToolTip = error.Message;
        return words;
    }

    /// The line under the program: AI 응답 대기 중 with Bloom AI에게 맡기기 while an external agent has not taken the event;
    /// AI 작업 중 on the card whose event the AI answers now, and a note that it went to the AI from then to the next input.
    private void SyncStatus()
    {
        const double RingSize = 13, RingWide = 2;
        status.Children.Clear();
        if (agent == BoardUiActionState.Waiting)
        {
            // it is the AI that is waited for, so this has none of the amber of what waits for the user
            var waiting = Theme.T(Tr("AI 응답 대기 중", "Waiting for the AI"), LiveCardControls.CaptionSize, Theme.P.TextFaint, Theme.Regular, false);
            waiting.Margin = new Thickness(0, 0, 10, 6);
            var hand = LiveCardControls.KeepPress(BoardPanelKit.TextButton(Tr("Bloom AI에게 맡기기", "Hand off to Bloom AI"), () => HandToBoardAi?.Invoke()));
            hand.Margin = new Thickness(0, 0, 0, 6);
            var row = new WrapPanel();
            row.Children.Add(waiting);
            row.Children.Add(hand);
            status.Children.Add(row);
        }
        else if (sent && agent == BoardUiActionState.Running)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(new WorkRing(RingSize, RingWide, Theme.P.TextFaint) { Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center });
            row.Children.Add(Theme.T(Tr("AI 작업 중", "AI working"), LiveCardControls.CaptionSize, Theme.P.TextFaint, Theme.Regular, false));
            status.Children.Add(row);
        }
        else if (sent)
        {
            status.Children.Add(BoardPanelKit.Wrapped(Tr("AI에게 보냈습니다. 답은 채팅으로 옵니다.", "Sent to AI. The reply comes in the chat."), LiveCardControls.CaptionSize, Theme.P.TextFaint, keepWords: true));
        }
        status.Visibility = status.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
