using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The quick AI's earlier conversations (PastChats) in the launcher: when the tab shows, what opens and closes the panel,
/// and the conversation behind it, blurred and dimmed where it stands.
internal sealed partial class Launcher
{
    /// Behind the open panel: the blur, how much of the conversation still shows, and of the footer.
    private const double VeilBlur = 7, VeilShows = 0.4, FootShows = 0.55;

    private const int VeilMs = 240;

    private PastChats past = null!; // made with the body (WirePast)

    /// The blurred picture of the conversation, over it while the panel is open.
    private readonly Image veil = new() { Stretch = Stretch.Fill, IsHitTestVisible = false, Visibility = Visibility.Collapsed };

    private void WirePast()
    {
        past = new PastChats(RunPast, PastActions, TogglePast, () => Go(Mode.Threads)) { Visibility = Visibility.Collapsed };
        RenderOptions.SetBitmapScalingMode(veil, BitmapScalingMode.Linear);
        Grid.SetColumnSpan(veil, 2); // over the chat, as large
        content.Children.Add(veil);
        body.Children.Add(past);
        body.SizeChanged += (_, _) => ClosePast(now: true); // the picture is of the size it was
        PreviewMouseLeftButtonDown += (_, _) => Outside();
        PreviewMouseRightButtonDown += (_, _) => Outside();
        void Outside()
        {
            if (past.IsOpen && !actions.IsOpen && !past.IsMouseOver) ClosePast();
        }
    }

    /// The tab, while the chat shows and there is an earlier conversation; its dot while one waits.
    private void ShowPastTab()
    {
        var (any, waiting) = Mode == Mode.Chat ? Engine.Past(thread) : default;
        past.Visibility = any || past.IsOpen ? Visibility.Visible : Visibility.Collapsed;
        past.Waiting = waiting;
    }

    private void TogglePast()
    {
        if (past.IsOpen) ClosePast();
        else OpenPast();
    }

    /// Ctrl+L in the chat, a press on the tab: the panel; with no earlier conversation to put in it, the whole list.
    private void OpenPast()
    {
        if (Mode != Mode.Chat || past.IsOpen) return;
        if (!Engine.Past(thread).Any)
        {
            Go(Mode.Threads);
            return;
        }
        t3Menu?.Cancel();
        actions.Close();
        past.Open(PastRows());
        SetVeil(true, false);
        FocusBox();
    }

    private System.Collections.Generic.List<Section> PastRows() => Engine.PastChats(thread, PastChats.Fits(body.ActualHeight), () => Go(Mode.Threads));

    /// `now`: nothing moves (the window or the view goes, or its size changed).
    private void ClosePast(bool now = false)
    {
        if (!past.IsOpen) return;
        past.Close(now);
        SetVeil(false, now);
    }

    /// A conversation was deleted: the open panel's rows without it, or no panel when it was the last.
    private void PastDeleted()
    {
        if (!past.IsOpen) return;
        if (Engine.Past(thread).Any) past.Open(PastRows());
        else ClosePast();
        ShowPastTab();
    }

    private void RunPast(ResultItem item) => RunAction(new ActionItem { Title = item.Title, StayOpen = item.StayOpen, Run = item.Run! });

    private void PastActions(ResultItem item) => OpenActions(item, past.Chosen is { } row ? BoxOf(row) : null);

    /// The conversation behind the panel. It keeps its place and size: it only goes clear, under a picture of it blurred
    /// once (Blurred), so nothing is laid out again and nothing is worked out per frame. With animations or Windows'
    /// transparency effects off it is dimmed alone. Off, the picture goes as soon as it has faded.
    private void SetVeil(bool on, bool now)
    {
        int ms = now ? 0 : VeilMs;
        chat.IsHitTestVisible = !on;
        PastChats.Fade(foot, on ? FootShows : 1, ms, 0);
        if (on)
        {
            var picture = Motion.Moves && Theme.Acrylic ? Blurred.Of(chat, VeilBlur) : null;
            veil.Source = picture;
            veil.Visibility = picture is null ? Visibility.Collapsed : Visibility.Visible;
            if (picture is not null) PastChats.Fade(veil, VeilShows, ms, 0, from: 0);
            PastChats.Fade(chat, picture is null ? VeilShows : 0, ms, 0);
            return;
        }
        PastChats.Fade(chat, 1, ms, 0);
        PastChats.Fade(veil, 0, ms, 0, done: () =>
        {
            if (past.IsOpen) return;
            veil.Visibility = Visibility.Collapsed;
            veil.Source = null;
        });
    }

    /// A key while the panel is open: ↑ ↓ and Enter in it, Ctrl+K a row's actions, Ctrl+L the whole list, Esc closes it.
    /// False for any other, which does what it does in the chat.
    private bool PastKey(Key key, bool ctrl, bool shift)
    {
        switch (key)
        {
            case Key.Escape:
                ClosePast();
                return true;
            case Key.Up or Key.Down when !ctrl:
                past.Move(key == Key.Down ? 1 : -1);
                return true;
            case Key.PageUp or Key.PageDown:
                past.Move(key == Key.PageDown ? 8 : -8);
                return true;
            case Key.Enter when !ctrl && !shift && past.Chosen?.Item is { } item:
                RunPast(item);
                return true;
            case Key.K when ctrl && past.Chosen?.Item is { } on:
                PastActions(on);
                return true;
            case Key.L when ctrl:
                Go(Mode.Threads);
                return true;
            default:
                return false;
        }
    }

    /// QA: the panel opened with row `chosen` chosen, or closed, nothing moving.
    public void PastForQa(bool open, int chosen = 0)
    {
        if (!open)
        {
            ClosePast(now: true);
            return;
        }
        OpenPast();
        past.Choose(chosen);
    }
}
