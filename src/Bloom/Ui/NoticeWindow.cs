using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// The notices (App\Notices) as cards at the place picked in 설정 > 알림 (a corner, an edge or anywhere: NoticePlacement),
/// clear of the island window and a showing taskbar, at the top or the bottom, when they would cover them (NoticeIsland; they glide
/// along as the taskbar slides in and out), newest nearest the edge, at the size picked
/// there. Drawn like the timer card (AlarmWindow). Never takes the focus; a click closes a card (after the card's own
/// Click, if it has one: a turn's card goes to its session window), the mouse over one holds it, and a card with a key
/// (승인 대기) stays until Notices takes it away.
internal sealed class NoticeWindow : Window
{
    private const int MaxCards = 4;
    private readonly StackPanel stack = new() { Margin = new Thickness(0, StackEnd, 0, StackEnd) };

    /// The room round the cards (dip, in their own scale): each card's margin at its sides and above and below it,
    /// and the stack's above the first and below the last. The default style's shadow fills it.
    private const double CardSide = 10, CardEnd = 4, StackEnd = 4;
    private readonly ScaleTransform scale = new(1, 1);
    private readonly Dictionary<string, FrameworkElement> keyed = new();

    /// QA: laid out off-screen, never shown on the user's screens.
    public bool Offscreen;

    /// QA (`--qa-glass` windows): the window's top-left corner held at this point (dip), on the monitor the check uses.
    public Point? PinnedForQa;

    public NoticeWindow()
    {
        Title = "Bloom";
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        UseLayoutRounding = true;
        TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
        Content = new Border { Child = stack, LayoutTransform = scale };
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this);
            IntPtr hwnd = new WindowInteropHelper(this).Handle;
            long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
            Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(ex | Win32.WS_EX_NOACTIVATE)); // a click never takes the focus
            UnseenCards.Add(this);
        };
        SizeChanged += (_, _) => Place();
        UiStyle.Changed += Roomy;
        Closed += (_, _) => UiStyle.Changed -= Roomy;
        islandWatch.Tick += (_, _) =>
        {
            if (watching) WatchBar(NoticeIsland.TaskbarWindow); // Explorer may have replaced the taskbar
            if (!Offscreen && NoticeIsland.Look(true) != aboveSeen) Follow(); // the island grew, came back or went
        };
        glide.Tick += (_, _) => Glide();
        IsVisibleChanged += (_, _) => Watch(IsVisible);
    }

    private bool held;
    private bool topSeen = AtTop; // which edge the stack's order is for
    private Above aboveSeen; // the island and the taskbar as the cards were last placed
    private readonly Dictionary<FrameworkElement, DispatcherTimer> lives = new(); // the timers of the cards that expire
    private readonly DispatcherTimer islandWatch = new() { Interval = TimeSpan.FromSeconds(1) };

    // Following what is above the cards: while the taskbar moves, and for a moment after (the island turns into it or
    // back), the window steps toward its place every frame.
    private static readonly TimeSpan FollowFor = TimeSpan.FromMilliseconds(800);
    private readonly DispatcherTimer glide = new(DispatcherPriority.Render);
    private DateTime followUntil, glided;
    private bool watching;
    private IntPtr hook, taskbar;
    private Win32.WinEventProc? onMoved; // held here: the hook calls it

    /// The place picked in 설정 > 알림 as fractions (NoticePlacement).
    public static (double X, double Y) Spot => NoticePlacement.Of(Settings.Current.NoticeSpot, Settings.Current.NoticeX, Settings.Current.NoticeY, NoticeIsland.TaskbarAtTop);

    private static bool AtTop => NoticePlacement.AtTop(Spot.Y);

    /// The room the glass card's shadow needs past what the cards have (FloatCard.Extra), at the sides and at the ends.
    /// The window grows by it and Target moves it back by as much: the cards stay where they were.
    private static Size MoreRoom => new(FloatCard.Extra(CardSide), FloatCard.Extra(CardEnd + StackEnd));

    /// The stack's margin for the style shown (the window is placed again as its size changes).
    private void Roomy()
    {
        var more = MoreRoom;
        var margin = new Thickness(more.Width, StackEnd + more.Height, more.Width, StackEnd + more.Height);
        if (stack.Margin != margin) stack.Margin = margin;
    }

    /// The card scale of the size picked in 설정 > 알림.
    public static double SizeScale => Settings.Current.NoticeSize switch { "s" => 0.85, "l" => 1.2, "xl" => 1.4, _ => 1 };

    /// While the place is being picked (NoticePlacer) the cards are out of sight but kept, with their timers and keys;
    /// a card that comes meanwhile waits with them. Let go, they show at the new place.
    public void Hold(bool on)
    {
        held = on;
        if (on)
        {
            foreach (var life in lives.Values) life.Stop();
            Hide();
            return;
        }
        foreach (var life in lives.Values) life.Start();
        if (stack.Children.Count == 0) return;
        Show();
        Place();
    }

    /// A new card (one with the same key replaces the old one); whether it stayed (a made-up one goes at once when
    /// four real cards are up).
    public bool Add(Notice n)
    {
        Orient();
        scale.ScaleX = scale.ScaleY = SizeScale;
        Roomy();
        if (n.Key is { } k && keyed.Remove(k, out var old))
        {
            stack.Children.Remove(old);
            TellGone(old);
        }
        var card = Card(n);
        if (AtTop) stack.Children.Insert(0, card);
        else stack.Children.Add(card);
        if (n.Key is { } key) keyed[key] = card;
        while (stack.Children.Count > MaxCards) Dismiss(Farthest(), false);
        if (!stack.Children.Contains(card)) return false;
        if (!IsVisible && !held) Show();
        Place();
        Enter(card);
        if (!held && !n.Sample) Announcements.Say(this, n.Title, "notice");
        return true;
    }

    /// The cards in the order of the edge they are at: newest nearest it. Turned over when the place moved to the
    /// other side.
    private void Orient()
    {
        if (topSeen == AtTop) return;
        topSeen = AtTop;
        var cards = stack.Children.Cast<UIElement>().Reverse().ToList();
        stack.Children.Clear();
        foreach (var c in cards) stack.Children.Add(c);
    }

    /// A preview never pushes a real card out; a completion or other passing card never displaces an
    /// unanswered request. Within the same priority the oldest one leaves.
    private FrameworkElement Farthest()
    {
        var cards = stack.Children.OfType<FrameworkElement>().ToList();
        if (AtTop) cards.Reverse();
        return cards.FirstOrDefault(c => c.Tag is Notice { Sample: true })
            ?? cards.FirstOrDefault(c => c.Tag is Notice { Key: null, Kind: not "waiting" })
            ?? cards.FirstOrDefault(c => c.Tag is Notice { Gone: null, Questions: null }) ?? cards[0];
    }

    /// The made-up cards of 미리 보기 go; the real ones (an approval waiting among them) stay.
    public void ClearSamples()
    {
        foreach (var card in stack.Children.OfType<FrameworkElement>().Where(c => c.Tag is Notice { Sample: true }).ToList()) Dismiss(card, false);
    }

    /// A card's text line is typed in (AskUserQuestion's 기타): the window takes the focus for it, and goes back to
    /// never taking it after.
    public void Typing(bool on)
    {
        IntPtr hwnd = new WindowInteropHelper(this).Handle;
        if (hwnd == IntPtr.Zero) return;
        long ex = Win32.GetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE).ToInt64();
        Win32.SetWindowLongPtr(hwnd, Win32.GWL_EXSTYLE, new IntPtr(on ? ex & ~Win32.WS_EX_NOACTIVATE : ex | Win32.WS_EX_NOACTIVATE));
        if (on && !IsActive) Unattended.Activate(this);
    }

    /// The card with this key goes (its 승인 대기 ended).
    public void Remove(string key)
    {
        if (keyed.TryGetValue(key, out var card)) Dismiss(card, true);
    }

    /// The card of this very notice goes, at once: what its button opens can take a picture of the screen it lies on.
    public void Remove(Notice n)
    {
        if (Of(n) is { } card) Dismiss(card, false);
    }

    /// `next` in the place of the card of `n`, with a time of its own; a new card when that one is gone.
    public void Replace(Notice n, Notice next)
    {
        if (Of(n) is not { } card)
        {
            Add(next);
            return;
        }
        int at = stack.Children.IndexOf(card);
        stack.Children.RemoveAt(at);
        Forget(card);
        TellGone(card);
        stack.Children.Insert(at, Card(next));
    }

    private FrameworkElement? Of(Notice n) => stack.Children.OfType<FrameworkElement>().FirstOrDefault(c => ReferenceEquals(c.Tag, n));

    public void Clear()
    {
        var all = stack.Children.OfType<FrameworkElement>().ToList();
        stack.Children.Clear();
        keyed.Clear();
        Hide();
        foreach (var card in all)
        {
            Forget(card);
            TellGone(card);
        }
    }

    /// A card off the window stops its timer and leaves `lives`: one that was never shown (it came while held) gets
    /// no Unloaded.
    private void Forget(FrameworkElement card)
    {
        if (lives.Remove(card, out var life)) life.Stop();
    }

    /// A card is off the window: its notice's Gone (an approval card left unanswered: the terminal asks).
    private static void TellGone(FrameworkElement card) => (card.Tag as Notice)?.Gone?.Invoke();

    public void Capture(string file) => Shots.Save((FrameworkElement)Content, file);

    private void Place()
    {
        if (PinnedForQa is { } pin)
        {
            Left = pin.X;
            Top = pin.Y;
            return;
        }
        if (Offscreen)
        {
            Left = Top = -32000;
            return;
        }
        Orient();
        var at = Target(NoticeIsland.Look(true));
        Left = at.X;
        if (!glide.IsEnabled) Top = at.Y; // while following, the glide takes it there
    }

    /// Where the cards go with this above them: the picked place, kept clear of the island and a showing taskbar.
    private Point Target(Above above)
    {
        var wa = SystemParameters.WorkArea;
        // placed by the cards with the room they have in every style; the further room a style's shadow asks for hangs outside that
        double moreX = MoreRoom.Width * scale.ScaleX, moreY = MoreRoom.Height * scale.ScaleY;
        var size = new Size(Math.Max(0, ActualWidth - (2 * moreX)), Math.Max(0, ActualHeight - (2 * moreY)));
        var (x, y) = Spot;
        aboveSeen = above;
        var at = NoticePlacement.AvoidAll(wa, size, NoticePlacement.At(wa, size, x, y), above.Boxes);
        return new Point(at.X - moreX, at.Y - moreY);
    }

    /// While the cards show: the island looked at once a second, the taskbar's moves as they happen (a hook on explorer's
    /// window moves, read for its taskbar window only) and the work area's changes (a taskbar docked or let go).
    private void Watch(bool on)
    {
        on &= !Offscreen && PinnedForQa is null;
        islandWatch.IsEnabled = on;
        if (on == watching) return;
        watching = on;
        if (on)
        {
            SystemParameters.StaticPropertyChanged += OnSystem;
            WatchBar(NoticeIsland.TaskbarWindow);
            return;
        }
        SystemParameters.StaticPropertyChanged -= OnSystem;
        WatchBar(IntPtr.Zero);
        glide.Stop();
    }

    private void WatchBar(IntPtr bar)
    {
        if (taskbar == bar) return;
        taskbar = bar;
        if (hook != IntPtr.Zero) Win32.UnhookWinEvent(hook);
        hook = IntPtr.Zero;
        if (taskbar == IntPtr.Zero || Win32.GetWindowThreadProcessId(taskbar, out uint pid) == 0) return;
        onMoved ??= (_, _, hwnd, idObject, _, _, _) =>
        {
            if (idObject == 0 && hwnd == taskbar) Follow(); // the window itself, not a part of it
        };
        hook = Win32.SetWinEventHook(Win32.EVENT_OBJECT_LOCATIONCHANGE, Win32.EVENT_OBJECT_LOCATIONCHANGE, IntPtr.Zero, onMoved, pid, 0, Win32.WINEVENT_OUTOFCONTEXT | Win32.WINEVENT_SKIPOWNPROCESS);
    }

    private void OnSystem(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SystemParameters.WorkArea)) Follow();
    }

    /// Something above the cards moved: they follow it for a while, a step every frame.
    private void Follow()
    {
        if (Offscreen || !IsVisible) return;
        followUntil = DateTime.UtcNow + FollowFor;
        if (glide.IsEnabled) return;
        int fps = Settings.Current.AnimationFps;
        glide.Interval = TimeSpan.FromMilliseconds(fps > 0 ? 1000.0 / fps : 15);
        glided = DateTime.UtcNow;
        glide.Start();
    }

    /// One frame of following: the place under what is above now, and the window a step nearer to it (there at once when
    /// nothing may slide); done once it is there and nothing has moved for a while.
    private void Glide()
    {
        var now = DateTime.UtcNow;
        double ms = (now - glided).TotalMilliseconds;
        glided = now;
        var to = Target(NoticeIsland.Look(false));
        Left = to.X;
        double gap = to.Y - Top;
        Top = !Motion.Moves || Math.Abs(gap) < 0.5 ? to.Y : Top + (gap * (1 - Math.Exp(-ms / 60)));
        if (Top == to.Y && now > followUntil) glide.Stop();
    }

    /// One card as this window holds it, at the picked size, without its timer or click (the place picker's card).
    public static FrameworkElement Sheet(Notice n) => new Border
    {
        Child = new StackPanel { Margin = new Thickness(0, StackEnd, 0, StackEnd), Children = { Face(n, out _, out _) } },
        LayoutTransform = new ScaleTransform(SizeScale, SizeScale),
    };

    private FrameworkElement Card(Notice n)
    {
        var card = Face(n, out var reply, out var picture);
        card.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            n.Click?.Invoke();
            Dismiss(card, true);
        };
        if (n.Key is null) // a keyed card stays until its wait ends
        {
            var life = new DispatcherTimer { Interval = TimeSpan.FromSeconds(Math.Clamp(Settings.Current.NoticeSeconds, 2, 60) + (n.Kind is "limit" or "recover" ? 4 : 0)) };
            life.Tick += (_, _) =>
            {
                life.Stop();
                Dismiss(card, true);
            };
            card.MouseEnter += (_, _) => life.Stop();
            void Later()
            {
                // pointed at, typed in (a reply row), its reply being sent or kept after a send that failed, or its picture
                // being dragged away
                if (card.IsMouseOver || card.IsKeyboardFocusWithin || reply?.Holding == true || picture?.Holding == true) return;
                life.Interval = TimeSpan.FromSeconds(2);
                life.Start();
            }
            card.MouseLeave += (_, _) => Later();
            card.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(Later); // the focus moved on: once it settled
            void Released()
            {
                if (!held && lives.ContainsKey(card)) Later(); // still up, and not waiting out the place picker
            }
            if (reply is not null) reply.Released += Released;
            if (picture is not null)
            {
                picture.Held += life.Stop;
                picture.Released += Released;
            }
            card.Unloaded += (_, _) => Forget(card);
            lives[card] = life;
            if (!held) life.Start(); // a card that comes while held starts its time when it shows
        }
        return card;
    }

    /// A question supplies its own heading and controls. Everything else starts with the same two-line strip.
    private static SmoothBorder Face(Notice n, out NoticeReplyView? replyView, out NoticePictureView? picture)
    {
        picture = n.Picture is { } shown ? new NoticePictureView(shown) : null;
        replyView = n.Questions is null && n.Reply is { } reply ? new NoticeReplyView(reply, n.Buttons) : null;
        var card = new SmoothBorder
        {
            Role = () => Radii.Panel,
            Padding = n.Questions is null ? new Thickness(11, 11, 15, 11) : new Thickness(15), // with the inside rim: 12/16 or 16 all round
            Width = 330,
            Margin = new Thickness(CardSide, CardEnd, CardSide, CardEnd),
            Cursor = Cursors.Hand,
            Child = n.Questions is null ? Contents(n, replyView, picture) : new NoticeQuestionsView(n),
            Tag = n,
            // A tooltip over a question or a reply field would cover the choices or what is being typed.
            ToolTip = n.Questions is not null || n.Reply is not null ? null : (n.Detail is { Length: > 0 } ? $"{n.Title}\n{n.Detail}" : n.Title) + (n.Body is { Length: > 0 } ? "\n" + n.Body : "") + (n.Click is null ? "" : "\n" + (n.Tip is { } tip ? tip : n.Kind == "windows" ? Tr("클릭하면 Windows 알림 센터를 엽니다", "Click to open Windows Notification Center") : Tr("클릭하면 세션 창으로 이동합니다", "Click to go to session window"))),
        };
        replyView?.Follow(card);
        FloatCard.Follow(card);
        return card;
    }

    private static StackPanel Contents(Notice n, NoticeReplyView? reply, NoticePictureView? picture)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(CardWords.Title(n.Title));
        if (n.State.Length > 0 || n.Tool.Length > 0 || n.Time is not null || n.Badge is not null)
        {
            var ink = n.Kind switch
            {
                "waiting" => TaskTone.WaitingInk,
                "start" => TaskTone.RunningInk,
                "done" => TaskTone.DoneInk,
                "limit" => Theme.P.Warn,
                "recover" => Theme.P.Ok,
                _ => Theme.P.TextDim,
            };
            var under = CardWords.Words(n.State, ink, n.Tool, n.Badge, n.Time);
            under.Margin = new Thickness(0, -1, under.Margin.Right, 0);
            words.Children.Add(under);
        }
        if (n.Detail is { Length: > 0 } detail)
        {
            var note = Theme.T(detail, TextSize.Aside, Theme.P.TextDim);
            note.LineHeight = 18;
            note.Margin = new Thickness(0, 4, 0, 0);
            words.Children.Add(note);
        }
        var icon = ChatStrip.Tile(Mark(n));
        var strip = new ChatStrip(icon, words, end: picture) { MinHeight = ChatStrip.Seat };
        icon.VerticalAlignment = VerticalAlignment.Top;
        var all = new StackPanel { Children = { strip } };
        // The whole request must remain readable before Allow, even when its command is many lines long.
        if (n.Body is { Length: > 0 } body)
        {
            var command = new TextBlock { Text = body, TextWrapping = TextWrapping.Wrap, FontFamily = Theme.Mono, FontSize = TextSize.Aside, LineHeight = 16, Foreground = Theme.P.Text };
            var scroll = ToolUi.Scroll(command);
            scroll.MaxHeight = 10 * command.LineHeight;
            all.Children.Add(new SmoothBorder
            {
                Background = Theme.P.Well,
                Role = () => Radii.Raised,
                Padding = new Thickness(8, 5, 8, 6),
                Margin = new Thickness(CardWords.Indent, 4, 0, 0),
                Child = scroll,
            });
        }
        if (reply is not null)
        {
            reply.Margin = new Thickness(CardWords.Indent, 0, 0, 0);
            all.Children.Add(reply);
        }
        else if (n.Buttons is { Count: > 0 } || n.Action is not null)
        {
            bool main = n.Kind == "waiting" && n.Action is not null;
            var last = n.Action is { } action && n.ActionText is { Length: > 0 } label ? ActionButton.Make(label, main, () =>
            {
                if (n.Kind == "neutral") Notices.Drop(n);
                action();
            }) : null;
            var row = Choices(n.Buttons, last: last, main: main);
            row.Margin = new Thickness(CardWords.Indent, 10, 0, 0);
            all.Children.Add(row);
        }
        return all;
    }

    private static FrameworkElement Mark(Notice n)
    {
        // These are tool names, not model IDs: an unrecognized model ID defaults to Claude.
        if (n.State.Length > 0)
        {
            if (n.Tool.StartsWith("Claude", StringComparison.OrdinalIgnoreCase)) return AiMark.Of("claude", 18);
            if (n.Tool.StartsWith("Codex", StringComparison.OrdinalIgnoreCase) || n.Tool.StartsWith("ChatGPT", StringComparison.OrdinalIgnoreCase))
                return AiMark.Of("chatgpt", 18);
        }
        return Theme.Glyph(n.Mark ?? (n.Picture is null ? Glyph(n.Kind) : G.Camera), 17, Theme.P.TileOff);
    }

    public static Panel Choices(IReadOnlyList<(string Text, Action Run)>? buttons, SmoothBorder? first = null, SmoothBorder? last = null, bool main = false)
    {
        var keys = new List<SmoothBorder>();
        if (first is not null) keys.Add(first);
        foreach (var (label, run) in buttons ?? []) keys.Add(ActionButton.Make(label, false, run));
        if (last is not null) keys.Add(last);
        foreach (var key in keys)
        {
            // Only 252 remain beside the mark. Give a third action room before breaking the line.
            if (first is null && keys.Count >= 3) key.Padding = new Thickness(10, 0, 10, 0);
            ((InvokeBorder)key).TakeKeyboard();
        }
        if (main) return ActionButton.Line([.. keys]);
        var row = new StepRows(right: false);
        foreach (var key in keys)
        {
            key.Margin = default;
            row.Children.Add(key);
        }
        return row;
    }

    private static char Glyph(string kind) => kind switch
    {
        "start" => G.Gears,
        "waiting" => G.Clock,
        "limit" => G.Warning,
        "recover" => G.Sync,
        "windows" => G.Bell,
        "neutral" => G.Letters,
        _ => G.Done,
    };

    private void Enter(FrameworkElement card)
    {
        if (Motion.Moves)
        {
            var move = new TranslateTransform();
            card.RenderTransform = move;
            move.BeginAnimation(TranslateTransform.YProperty, Motion.Paced(new DoubleAnimation(AtTop ? -Motion.Step : Motion.Step, 0, TimeSpan.FromMilliseconds(Motion.EnterMs))
            {
                EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                FillBehavior = FillBehavior.Stop,
            }));
        }
        if (Motion.Fades) card.BeginAnimation(OpacityProperty, Motion.Paced(new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(Motion.QuickMs)) { FillBehavior = FillBehavior.Stop }));
    }

    /// Out (faded when fades are on); the window hides with the last card.
    private void Dismiss(FrameworkElement card, bool fade)
    {
        foreach (var (k, c) in keyed)
            if (c == card)
            {
                keyed.Remove(k);
                break;
            }
        void Gone()
        {
            bool shown = stack.Children.Contains(card); // else cleared or replaced meanwhile, which told it already
            stack.Children.Remove(card);
            Forget(card);
            if (stack.Children.Count == 0) Hide();
            if (shown) TellGone(card);
        }
        if (!fade || !Motion.Fades || !stack.Children.Contains(card))
        {
            Gone();
            return;
        }
        card.IsHitTestVisible = false;
        var a = Motion.Paced(new DoubleAnimation(0, TimeSpan.FromMilliseconds(Motion.ExitMs)));
        a.Completed += (_, _) => Gone();
        card.BeginAnimation(OpacityProperty, a);
    }
}
