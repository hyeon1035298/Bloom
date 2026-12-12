using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Board.A2ui;
using Bloom.Board.App;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// One live card's surface drawn as Bloom controls, for any owner (a card on the canvas, a bubble in the AI chat): fed a
/// surface state (Show), it draws the tree the A2UI core resolves and never evaluates a binding itself. Input is two-way
/// through the core: a check box, a chip and a slider write at once, a text box 400 ms after the last key or when it
/// loses the focus, and each write raises DataWritten with the whole new data model (the owner stores it). A button's
/// local function runs here (setValue and toggleValue as a write, openUrl and copyText through the kit's shell); an
/// agent action is raised as AgentAction for the owner to send. A state whose tree has the same shape as the one shown
/// updates the controls in place, so a change from elsewhere never takes the box being typed in away; a new shape
/// rebuilds and puts what was being typed back on top. It is also the card's picture (IBoardUiPicture): a copy drawn
/// off the screen from the state with the typed text in it.
internal sealed class A2uiView : Border, IBoardUiPicture, IDisposable
{
    /// Typing is written this long after the last key.
    public const int TypingMs = 400;

    /// Props an in-place update shows anew; a change in any other part of the tree rebuilds it.
    private static readonly HashSet<string> LiveProps = new(StringComparer.Ordinal) { "text", "label", "value", "placeholder", "hex", "name", "description" };

    private readonly A2uiKit kit;
    private readonly Func<string, ImageSource?>? image;
    private readonly Border body = new();
    private readonly StackPanel status = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer typing;
    private readonly HashSet<string> opened = new(StringComparer.Ordinal);
    private readonly Dictionary<string, int> tabs = new(StringComparer.Ordinal);
    private A2uiSurfaceState? state;
    private A2uiTree? tree;
    private string signature = "";
    private A2uiControls? controls;
    private BoardUiActionState agent;
    private bool sent, rebuilding, disposed;
    private int shown;

    /// `image`: the picture for a media URL the owner has stored (null: an empty frame).
    public A2uiView(A2uiKit kit, Func<string, ImageSource?>? image = null)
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

    /// A user's input changed the data model: the whole new one (one write, one undo step for a board).
    public event Action<JsonObject>? DataWritten;

    /// A button's agent action was pressed (A2uiNodeAction.ToMessage is what goes to the agent).
    public event Action<A2uiNodeAction>? AgentAction;

    /// The waiting line's Bloom AI에게 맡기기 was pressed.
    public event Action? HandToBoardAi;

    /// The view looks different now (a kept picture of it is out of date).
    public event Action? Changed;

    /// The state shown, as last written or given.
    public A2uiSurfaceState? State => state;

    /// The state shown with what is typed but not yet written folded in: what the card looks like right now.
    public A2uiSurfaceState? CurrentState
    {
        get
        {
            if (state is null || controls is null) return state;
            var current = state;
            foreach (var entry in controls.Entries)
            {
                if (!entry.Dirty || entry.Path is null) continue;
                var written = current.Write(entry.Path, JsonValue.Create(entry.Text));
                if (written.Ok) current = current.WithData(written.Data!);
            }
            return current;
        }
    }

    /// Where the card's agent action stands: Waiting shows 응답 대기 중 with Bloom AI에게 맡기기, Running locks the agent buttons.
    public BoardUiActionState AgentState => agent;

    internal A2uiKit Kit => kit;

    /// The box built for `nodeId`, when it is a TextField or a DateTimeInput shown now.
    internal A2uiTextEntry? TextEntry(string nodeId) => controls?.Text(nodeId);

    /// The node shown for `id` (a template's copy has its own id), resolved as the view shows it.
    internal A2uiNode? Node(string id) => tree?.Find(id);

    /// Shows `next`: in place when its tree has the shape of the one shown, else built anew with the typing kept.
    /// `redraw` builds anew anyway (the owner's pictures changed).
    public void Show(A2uiSurfaceState next, bool redraw = false)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (disposed) return;
        shown++;
        state = next;
        var resolved = next.Resolve(kit.Catalogs, A2uiKit.Culture);
        string shape = Signature(resolved);
        if (!redraw && controls is not null && shape == signature)
        {
            tree = resolved;
            controls.Update(resolved);
        }
        else
        {
            Rebuild(resolved, shape);
        }
        Changed?.Invoke();
    }

    public void SetAgentState(BoardUiActionState next)
    {
        if (disposed || agent == next) return;
        agent = next;
        controls?.LockAgent(next == BoardUiActionState.Running);
        SyncStatus();
        Changed?.Invoke();
    }

    /// The theme, the accent or the style changed: built again in it, the typing kept.
    public void Restyle()
    {
        if (disposed || state is null) return;
        Rebuild(tree ?? state.Resolve(kit.Catalogs, A2uiKit.Culture), signature);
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
        DataWritten = null;
        AgentAction = null;
        HandToBoardAi = null;
        Changed = null;
    }

    /// A second view of the same state with the typing folded in, laid out off the screen at `size` and drawn.
    public ImageSource? Render(Size size, double scale)
    {
        if (disposed || CurrentState is not { } current) return null;
        var copy = new A2uiView(kit, image) { agent = agent, sent = sent };
        copy.opened.UnionWith(opened);
        foreach (var (id, index) in tabs) copy.tabs[id] = index;
        copy.Show(current);
        try
        {
            return BoardUiLayer.Snapshot(copy, size, scale);
        }
        finally
        {
            copy.Dispose();
        }
    }

    // ── what the controls call ──────────────────────────────────────────────────────────────────

    /// A user's value at an absolute data path; false when the core refuses it (a data limit).
    internal bool Write(string path, JsonNode? value)
    {
        if (disposed || state is null) return false;
        var written = state.Write(path, value);
        if (!written.Ok)
        {
            Log.Write($"[live card] {written.Error!.Code}: {written.Error.Message}");
            return false;
        }
        Commit(written.Data!);
        return true;
    }

    /// A key in a box: written after a pause (a DateTimeInput waits for Enter or the focus to leave, as half a date is
    /// not one).
    internal void Typed(A2uiTextEntry entry)
    {
        if (rebuilding || entry.Setting || disposed) return;
        entry.Dirty = true;
        entry.ShowProblem?.Invoke(null);
        typing.Stop();
        typing.Start();
        Changed?.Invoke();
    }

    /// The focus left a box, or Enter was pressed in a one-line one: its text is written now.
    internal void Done(A2uiTextEntry entry)
    {
        if (rebuilding || disposed) return;
        Commit(entry);
    }

    /// A button (or a ColorSwatch) pressed: the typing is written first, then its action runs as the data stands; a
    /// Modal's trigger opens or closes its content too.
    internal void Press(string nodeId)
    {
        if (disposed || state is null) return;
        string? modal = controls?.ModalOf(nodeId);
        Flush();
        if (state is null) return;
        var action = state.Resolve(kit.Catalogs, A2uiKit.Culture).Find(nodeId)?.Action;
        if (action is { Error: null })
        {
            switch (action.Kind)
            {
                case A2uiActionKind.DataChange:
                    Commit(action.Data!);
                    break;
                case A2uiActionKind.OpenUrl:
                    kit.Shell.OpenLink(action.Url!);
                    break;
                case A2uiActionKind.CopyText:
                    kit.Shell.Copy(action.Text ?? "");
                    break;
                case A2uiActionKind.SendToAgent when agent != BoardUiActionState.Running:
                    AgentAction?.Invoke(action);
                    sent = true;
                    SyncStatus();
                    Changed?.Invoke();
                    break;
            }
        }
        else if (action?.Error is { } error)
        {
            Log.Write($"[live card] {error.Code}: {error.Message}");
        }
        if (modal is not null) Toggle(modal);
    }

    /// Opens or closes a Modal's content in place.
    internal void Toggle(string modalId)
    {
        if (!opened.Remove(modalId)) opened.Add(modalId);
        Restyle();
    }

    internal bool IsOpen(string modalId) => opened.Contains(modalId);

    internal int TabOf(string tabsId) => tabs.TryGetValue(tabsId, out int index) ? index : 0;

    internal void SelectTab(string tabsId, int index)
    {
        tabs[tabsId] = index;
        Restyle();
    }

    internal ImageSource? ImageFor(string url) => image?.Invoke(url);

    internal bool AgentLocked => agent == BoardUiActionState.Running;

    // ── inside ──────────────────────────────────────────────────────────────────────────────────

    private void Commit(JsonObject data)
    {
        if (state is null) return;
        sent = false;
        SyncStatus();
        int before = shown;
        state = state.WithData(data);
        DataWritten?.Invoke(data.DeepClone().AsObject());
        // an owner that stores the write shows it back (Show); one that does not leaves it to this view
        if (shown == before && !disposed) Show(state);
    }

    private void Commit(A2uiTextEntry entry)
    {
        if (!entry.Dirty) return;
        if (entry.Path is null)
        {
            entry.Dirty = false;
            return;
        }
        string? value = entry.Normalize is { } check ? check(entry.Text) : entry.Text;
        if (value is null) return; // the problem is shown under the box; the text stays to be fixed
        entry.Dirty = false;
        if (!Write(entry.Path, JsonValue.Create(value)))
            entry.ShowProblem?.Invoke(Tr("값을 저장하지 못했습니다.", "This value could not be saved."));
    }

    private void OnTypingPaused(object? sender, EventArgs e)
    {
        typing.Stop();
        if (controls is null) return;
        foreach (var entry in controls.Entries.ToList())
            if (entry.Normalize is null) Commit(entry);
    }

    /// Built anew from `resolved`; what was typed and not written goes back into the box of the same node, and the
    /// focus too when one of them had it.
    private void Rebuild(A2uiTree resolved, string shape)
    {
        var typed = controls?.Entries.Where(e => e.Dirty).Select(e => (e.NodeId, e.Text)).ToList() ?? [];
        string? focused = controls?.Entries.FirstOrDefault(e => e.Box.IsKeyboardFocusWithin)?.NodeId;
        rebuilding = true;
        try
        {
            controls = new A2uiControls(this, kit);
            body.Child = resolved.Root is { } root ? controls.Build(root) : Failure(resolved);
            foreach (var (id, text) in typed) controls.Text(id)?.Restore(text);
            if (focused is not null && controls.Text(focused) is { } again)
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
        tree = resolved;
        signature = shape;
        SyncStatus();
        if (typed.Count > 0)
        {
            typing.Stop();
            typing.Start();
        }
    }

    /// A surface that cannot be drawn says so; the core's reason (for the agent) is its tooltip.
    private static FrameworkElement? Failure(A2uiTree resolved)
    {
        if (resolved.Error is not { } error) return null; // an empty surface: nothing yet
        var words = BoardPanelKit.Wrapped(Tr("라이브 카드를 표시할 수 없습니다.", "This live card cannot be shown."), A2uiControls.CaptionSize, Theme.P.TextFaint, keepWords: true);
        words.ToolTip = error.Message;
        return words;
    }

    /// The line under the surface: 응답 대기 중 with Bloom AI에게 맡기기 while an external agent has not taken the action,
    /// else a note that an action went to the AI until the next input.
    private void SyncStatus()
    {
        status.Children.Clear();
        if (agent == BoardUiActionState.Waiting)
        {
            var dot = new Ellipse { Width = 7, Height = 7, Fill = Theme.P.Warn, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
            var words = Theme.T(Tr("응답 대기 중", "Waiting for a reply"), 12, Theme.P.TextDim, Theme.Medium, false);
            var waiting = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 6), VerticalAlignment = VerticalAlignment.Center };
            waiting.Children.Add(dot);
            waiting.Children.Add(words);
            var hand = A2uiControls.KeepPress(BoardPanelKit.TextButton(Tr("Bloom AI에게 맡기기", "Hand off to Bloom AI"), () => HandToBoardAi?.Invoke()));
            hand.Margin = new Thickness(0, 0, 0, 6);
            var row = new WrapPanel();
            row.Children.Add(waiting);
            row.Children.Add(hand);
            status.Children.Add(row);
        }
        else if (sent)
        {
            status.Children.Add(BoardPanelKit.Wrapped(Tr("AI에게 보냈습니다. 답은 채팅으로 옵니다.", "Sent to AI. The reply comes in the chat."), A2uiControls.CaptionSize, Theme.P.Ok, keepWords: true));
        }
        status.Visibility = status.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// The tree's shape: every node's id, type, children and slots, and each prop an in-place update does not show.
    private static string Signature(A2uiTree resolved)
    {
        var shape = new StringBuilder();
        if (resolved.Error is { } error) shape.Append('!').Append(error.Message).Append('\n');
        foreach (var node in resolved.Nodes)
        {
            shape.Append(node.Id).Append('|').Append(node.Type).Append('|').Append(node.Children.Count).Append('|');
            foreach (string slot in node.Slots.Keys.Order(StringComparer.Ordinal)) shape.Append(slot).Append(',');
            foreach (var (key, value) in node.Props)
                if (!LiveProps.Contains(key)) shape.Append(key).Append('=').Append(A2uiJson.ToJsonText(value)).Append(';');
            shape.Append(node.Action?.Kind).Append(node.Error is null ? "" : "!").Append('\n');
        }
        return shape.ToString();
    }
}
