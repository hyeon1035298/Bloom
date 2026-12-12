using System;
using System.Linq;
using System.Text.Json.Nodes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.OpenUi;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// One live card's program drawn as Bloom controls, for any owner (a card on the canvas, a bubble in the AI chat, a
/// draft card): fed an OpenUiSession (Show), it draws the session's evaluated tree and never evaluates an expression
/// itself. Input goes back through the session: each write raises StateWritten with the session's persistable state
/// (the owner stores it); a button's action runs through OpenUiSession.Trigger, @OpenUrl through the kit's shell, and a
/// continue_conversation event is raised as AgentAction for the owner to send. A preview (a program still coming) takes
/// no input. It is also the card's picture (IBoardUiPicture): a copy drawn off the screen.
internal sealed class LiveCardView : Border, IBoardUiPicture, IDisposable
{
    /// Typing is written this long after the last key.
    public const int TypingMs = 400;

    private readonly LiveCardKit kit;
    private readonly Func<string, ImageSource?>? image;
    private readonly Border body = new();
    private readonly StackPanel status = new() { Visibility = Visibility.Collapsed };
    private readonly DispatcherTimer typing;
    private OpenUiSession? session;
    private LiveCardControls? controls;
    private BoardUiActionState agent;
    private bool preview, sent, disposed;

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

    /// Where the card's agent action stands: Waiting shows 응답 대기 중 with Bloom AI에게 맡기기, Running locks the agent buttons.
    public BoardUiActionState AgentState => agent;

    internal LiveCardKit Kit => kit;

    /// The box built for statement `statementId`, when it is an Input or a DatePicker shown now.
    internal LiveCardTextEntry? TextEntry(string statementId) => controls?.Text(statementId);

    /// Shows `next`: in place when its tree has the shape of the one shown, else built anew with the typing kept.
    /// `preview`: a program still coming (no input). `redraw` builds anew anyway (the owner's pictures changed).
    public void Show(OpenUiSession next, bool preview = false, bool redraw = false)
    {
        ArgumentNullException.ThrowIfNull(next);
        if (disposed) return;
        bool same = ReferenceEquals(next, session) && this.preview == preview;
        session = next;
        this.preview = preview;
        if (!redraw && same && controls is not null) controls.Update(next);
        else Rebuild();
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
        if (disposed || session is null) return;
        Rebuild();
        Changed?.Invoke();
    }

    /// Writes whatever is typed and not written yet (a window closing, a button about to run).
    public void Flush() => typing.Stop();

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        typing.Stop();
        typing.Tick -= OnTypingPaused;
        StateWritten = null;
        AgentAction = null;
        HandToBoardAi = null;
        Changed = null;
    }

    /// A second view of the same session, laid out off the screen at `size` and drawn.
    public ImageSource? Render(Size size, double scale)
    {
        if (disposed || session is null) return null;
        var copy = new LiveCardView(kit, image) { agent = agent, sent = sent };
        copy.Show(session, preview);
        try
        {
            return BoardUiLayer.Snapshot(copy, size, scale);
        }
        finally
        {
            copy.Dispose();
        }
    }

    internal ImageSource? ImageFor(string url) => image?.Invoke(url);

    internal bool AgentLocked => agent == BoardUiActionState.Running;

    // ── what the controls call ──────────────────────────────────────────────────────────────────

    /// A control wrote to the session: the owner gets its persistable state, and the sent note goes.
    internal void Written()
    {
        if (disposed || preview || session is null) return;
        sent = false;
        SyncStatus();
        StateWritten?.Invoke(session.PersistableState());
        Show(session);
    }

    /// A pressable node pressed: the typing is written first, then its action runs in the session; its writes go to
    /// the owner, an @OpenUrl to the kit's shell, a continue_conversation event to AgentAction (not while the board AI
    /// answers).
    internal void Press(OpenUiNode node)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (disposed || preview || session is null) return;
        Flush();
        var result = session.Trigger(node);
        foreach (var error in result.Errors) Log.Write($"[live card] {error.Code}: {error.Message}");
        if (result.Writes.Count > 0) Written();
        foreach (var e in result.Events)
        {
            if (e.Type == OpenUiEvent.OpenUrl)
            {
                if (e.Params["url"]?.GetValue<string>() is { } url && BoardUiUrls.Link(url) is { } link) kit.Shell.OpenLink(link);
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

    // ── inside ──────────────────────────────────────────────────────────────────────────────────

    private void OnTypingPaused(object? sender, EventArgs e) => typing.Stop();

    /// Built anew from the session's tree; the controls draw nothing yet, so a card shows its header and status line.
    private void Rebuild()
    {
        controls = new LiveCardControls(this, kit);
        body.Child = session?.Root is { } root ? controls.Build(root) : Failure(session);
        controls.LockAgent(AgentLocked);
        SyncStatus();
    }

    /// A program that cannot be drawn says so; the first error (for the agent) is its tooltip.
    private static FrameworkElement? Failure(OpenUiSession? shown)
    {
        if (shown?.Errors.FirstOrDefault(e => !e.IsWarning) is not { } error) return null; // an empty program: nothing yet
        var words = BoardPanelKit.Wrapped(Tr("라이브 카드를 표시할 수 없습니다.", "This live card cannot be shown."), LiveCardControls.CaptionSize, Theme.P.TextFaint, keepWords: true);
        words.ToolTip = error.Message;
        return words;
    }

    /// The line under the program: 응답 대기 중 with Bloom AI에게 맡기기 while an external agent has not taken the event,
    /// else a note that an event went to the AI until the next input.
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
            var hand = LiveCardControls.KeepPress(BoardPanelKit.TextButton(Tr("Bloom AI에게 맡기기", "Hand off to Bloom AI"), () => HandToBoardAi?.Invoke()));
            hand.Margin = new Thickness(0, 0, 0, 6);
            var row = new WrapPanel();
            row.Children.Add(waiting);
            row.Children.Add(hand);
            status.Children.Add(row);
        }
        else if (sent)
        {
            status.Children.Add(BoardPanelKit.Wrapped(Tr("AI에게 보냈습니다. 답은 채팅으로 옵니다.", "Sent to AI. The reply comes in the chat."), LiveCardControls.CaptionSize, Theme.P.Ok, keepWords: true));
        }
        status.Visibility = status.Children.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }
}
