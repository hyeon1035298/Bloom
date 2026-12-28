using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A conversation: in the launcher under the search line (the composer there), or in the AI chat window, drawn the same in
/// both (WideAnswer). Only the message being streamed is re-rendered; the rest stays as built. Of a long one only what is
/// near the reader is drawn (ChatView.Gaps.cs).
internal sealed partial class ChatView : Grid, IComposerHost
{
    private readonly Host host;
    private readonly IChatHost owner;
    private readonly ScrollViewer scroll;
    private readonly StackPanel stack = new();
    private ChatThread? shown;
    private readonly Dictionary<ChatMessage, FrameworkElement> built = new();
    private readonly Dictionary<ChatMessage, MessageKey> builtText = new();

    public ChatView(Host host, IChatHost owner)
    {
        this.host = host;
        this.owner = owner;
        scroll = new ScrollViewer { Content = stack, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Focusable = false };
        scroll.Template = Launcher.ThinScroll();
        scroll.ScrollChanged += (_, e) =>
        {
            if (!ReferenceEquals(e.OriginalSource, scroll)) return; // each message's text box has a scroller of its own
            Settle();
            DrawSoon();
            LookSoon();
            told = true;
            Scrolled?.Invoke();
        };
        pictures = new MadePictures(scroll);
        IsVisibleChanged += (_, _) =>
        {
            Theme.ScaleChanged -= OnScale;
            if (!IsVisible) return;
            Theme.ScaleChanged += OnScale;
            if (opening) Dispatcher.BeginInvoke(Opened, System.Windows.Threading.DispatcherPriority.Loaded); // drawn while it was hidden
            else DrawSoon();
            LookSoon();
        };
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(scroll);
        SetRow(pending, 1);
        Children.Add(pending);
        Around = WideAnswer.Around;
    }

    private EdgeFade? edges;

    /// The conversation on the chat window's page, not the quick chat in the launcher.
    public void FadeEdges() => (edges ??= new EdgeFade(scroll)).Refresh();

    public void FocusComposer() => owner.FocusComposer();

    /// What an empty conversation shows in place of the sparkle and 무엇이든 물어보세요, when the window has its own (the
    /// chat window's greeting); null = the usual.
    public Func<ChatThread, FrameworkElement?>? EmptyFor { get; set; }

    /// What stands under the usual words of an empty conversation (the quick AI's accounts); null = nothing.
    public Func<ChatThread, FrameworkElement?>? EmptyFoot { get; set; }

    /// From those words to it, and from the sparkle to the words over it: closer than without it, so that the smallest
    /// launcher has room for all of it.
    private const double FootAbove = 14, FootWordsAbove = 8;

    /// The room over a missing tool's row.
    private const double NeedAbove = 20;

    public void ShowToast(string text) => owner.ShowToast(text);

    /// The AI chat window opens the T3 thread a conversation went on in (T3에서 이어 하기); null: its line isn't drawn.
    public Action<ChatHandoff>? OpenHandoff { get; set; }

    /// The AI chat window's conversation keeps a readable line length however wide the window gets (centered).
    public double ReadWidth
    {
        set
        {
            stack.MaxWidth = value;
            pending.MaxWidth = value;
        }
    }

    /// The room round the conversation in its place.
    public Thickness Around
    {
        set
        {
            if (stack.Margin == value) return;
            stack.Margin = value;
            pending.Margin = new Thickness(value.Left, 0, value.Right - ChipGap, PendingBelow);
        }
    }

    /// Between the chips of the files waiting, and under them.
    private const double ChipGap = 6, PendingBelow = 10;

    /// The files waiting for the next message, under the conversation (✕ takes one out).
    private readonly WrapPanel pending = new() { Visibility = Visibility.Collapsed };

    public void ShowPending(IReadOnlyList<string> files, Action<string> remove, IReadOnlyDictionary<string, string>? notes = null)
    {
        pending.Children.Clear();
        pending.Visibility = files.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        foreach (string f in files)
        {
            var chip = FileChip(f, false);
            var x = Theme.Glyph(G.Close, 9, Theme.P.TextFaint);
            x.Margin = new Thickness(8, 1, 0, 0);
            x.Cursor = System.Windows.Input.Cursors.Hand;
            x.ToolTip = Tr("빼기", "Remove");
            string file = f;
            x.MouseLeftButtonUp += (_, e) =>
            {
                remove(file);
                e.Handled = true;
            };
            if (notes is not null && notes.TryGetValue(f, out string? note))
            {
                // a file that can't go where the message goes (a T3 thread's limits): why, on its chip
                var why = Theme.T(note, 12.5, Theme.P.Warn, Theme.Regular, false);
                why.Margin = new Thickness(8, 0, 0, 0);
                why.VerticalAlignment = VerticalAlignment.Center;
                ((StackPanel)chip.Child).Children.Add(why);
                chip.BorderBrush = Theme.P.Warn;
                chip.ToolTip = note;
            }
            ((StackPanel)chip.Child).Children.Add(x);
            chip.Margin = new Thickness(0, 6, ChipGap, 0);
            pending.Children.Add(chip);
        }
    }

    /// A file as a small chip: its icon, its name, its size; a click opens it.
    private static SmoothBorder FileChip(string path, bool open)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var icon = Icons.Build(ChipIcon(path), 16);
        icon.Margin = new Thickness(0, 0, 7, 0);
        sp.Children.Add(icon);
        var name = Theme.T(Path.GetFileName(path), 13, Theme.P.Text, Theme.Regular);
        name.MaxWidth = 220;
        name.VerticalAlignment = VerticalAlignment.Center;
        sp.Children.Add(name);
        if (MadeLength(path) is { } size) // a file going away meanwhile shows no size rather than blanking the message
        {
            var sz = Theme.T(Engine.Size(size), 12.5, Theme.P.TextFaint, Theme.Regular, false);
            sz.Margin = new Thickness(7, 0, 0, 0);
            sz.VerticalAlignment = VerticalAlignment.Center;
            sp.Children.Add(sz);
        }
        var chip = new SmoothBorder
        {
            Child = sp,
            Background = Theme.P.Pane,
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Control(30),
            Height = 30,
            Padding = new Thickness(8, 0, 10, 0),
            ToolTip = path,
        };
        if (open)
        {
            chip.Cursor = System.Windows.Input.Cursors.Hand;
            chip.MouseLeftButtonUp += (_, e) =>
            {
                Launch.Open(path);
                e.Handled = true;
            };
        }
        return chip;
    }

    /// The kinds of file whose icon is the file's own (a program's, a shortcut's target's, an icon file's picture).
    private static readonly HashSet<string> OwnIcons = new(StringComparer.OrdinalIgnoreCase)
    {
        ".exe", ".dll", ".scr", ".cpl", ".ico", ".icl", ".cur", ".ani", ".lnk", ".url", ".website", ".appref-ms",
    };

    /// A chip's icon: one per kind of file (each sent file sits in a folder of its own, so keyed by path it would be
    /// read from the shell again for every file), the file's own for the kinds that have one. A missing file is keyed by
    /// its path: the shell gives it no icon, and that empty icon would otherwise stand for its whole kind.
    private static IconSpec ChipIcon(string path)
    {
        string ext = Path.GetExtension(path);
        return ext.Length == 0 || OwnIcons.Contains(ext) || !File.Exists(path) ? IconSpec.Shell(path) : IconSpec.Shell(path, "ext:" + ext.ToLowerInvariant());
    }

    /// 열기 on a file the AI made: a document opens; a file that would run something (a script, a program, a shortcut) is
    /// only shown in its folder, so a single click never runs what the AI wrote.
    internal static void OpenMade(string path)
    {
        if (!RunnableFiles.Is(path))
        {
            Launch.Open(path);
            return;
        }
        Launch.Reveal(path);
        Notices.Result(false, Tr("Bloom AI 파일", "Bloom AI file"), Tr($"‘{Path.GetFileName(path)}’ 폴더에서 표시", $"Showing ‘{Path.GetFileName(path)}’ in folder"),
            Tr("열면 실행되는 파일이라 바로 열지 않습니다. 내용을 확인한 뒤 직접 여세요.", "Executable files are not opened directly. Verify the file and open it manually."));
    }

    /// A link in an AI answer: a web address in the browser, a file or folder on this PC shown in its folder (never run);
    /// a path on another computer is refused without looking at it (Windows would sign in there with the user's account),
    /// and every other address goes to Web.Open, which refuses it.
    private static void FollowLink(string url)
    {
        var (kind, target) = DocLink.Resolve(url, null);
        if (kind == DocLink.Kind.Web || (kind == DocLink.Kind.None && !url.TrimStart().StartsWith('#')))
        {
            Browser.Web.Open(kind == DocLink.Kind.Web ? target : url);
            return;
        }
        if (kind == DocLink.Kind.None) return;
        if (DocLink.IsNetwork(target))
        {
            Log.Write("chat: refused a link to another computer");
            Notices.Result(false, Tr("Bloom 링크", "Bloom link"), Tr("링크 열지 않음", "Link blocked"), Tr("다른 컴퓨터의 파일 링크는 열지 않습니다", "File links pointing to other computers are blocked"));
            return;
        }
        if (File.Exists(target) || Directory.Exists(target)) Launch.Reveal(target);
        else Notices.Result(false, Tr("Bloom 링크", "Bloom link"), Tr($"‘{Path.GetFileName(target)}’ 파일 없음", $"File ‘{Path.GetFileName(target)}’ not found"), null);
    }

    /// A file's size, read once; null when it is gone (or vanished between the check and the read).
    internal static long? MadeLength(string path)
    {
        try
        {
            return File.Exists(path) ? new FileInfo(path).Length : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void ScrollBy(double dy) => ScrollGlide.By(scroll, dy, Motion.Wheel);

    /// The conversation scrolled or was laid out again (the AI chat window's rail marks the question being read).
    public event Action? Scrolled;

    /// The scroll position, the view's height and the content's: what the rail's mark is worked out from.
    public (double Offset, double Viewport, double Extent) ScrollState => (scroll.VerticalOffset, scroll.ViewportHeight, scroll.ExtentHeight);

    /// Where one message of the conversation shown starts, as TopsOf tells it; null for any other message too.
    public double? TopOf(ChatMessage m) => shown is { } t && t.Messages.IndexOf(m) is >= 0 and int i ? TopsOf(t, [i])?[0] : null;

    /// The pictures the answers made, and the files made for each answer drawn.
    private readonly MadePictures pictures;
    private readonly Dictionary<ChatMessage, MadeFiles> made = new();
    private bool lookQueued;

    /// The pictures near what is seen are decoded and the others let go, once what was drawn is laid out and scrolled to
    /// its place.
    private void LookSoon()
    {
        if (lookQueued || made.Count == 0) return;
        lookQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            lookQueued = false;
            if (!IsVisible) return;
            bool all = true;
            foreach (var files in made.Values) all &= files.Look();
            if (!all) LookSoon();
        }, System.Windows.Threading.DispatcherPriority.Input);
    }

    // larger pixels for the same places: the pictures are decoded again where they are too small now
    private void OnScale(double from, double to) => LookSoon();

    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        base.OnDpiChanged(oldDpi, newDpi);
        LookSoon();
    }

    /// The conversation scrolled so that a message starts a little under the view's top.
    public void ScrollTo(ChatMessage m)
    {
        ScrollGlide.End(scroll);
        Reach(m);
        if (TopOf(m) is { } top) scroll.ScrollToVerticalOffset(Math.Max(0, top - ScrollToGap));
    }

    /// How far under the view's top ScrollTo puts a message.
    private const double ScrollToGap = 16;

    public void Show(ChatThread t)
    {
        pendingReply = t.Messages.LastOrDefault() is { Streaming: true } last ? last : null;
        ScrollGlide.End(scroll);
        // Only messages arriving in the conversation on screen enter. Opening another one stands at its end.
        rise.Stop();
        int fresh = IsVisible && stack.Children.Count > 0 && ReferenceEquals(t, shown) ? builtCount : t.Messages.Count;
        if (!ReferenceEquals(t, shown)) cards.Clear();
        foreach (var kept in cards.Values) kept.Leave();
        shown = t;
        updateFor = null; // a change still waiting belongs to what was shown before (or is drawn now)
        built.Clear();
        builtText.Clear();
        made.Clear();
        stack.Children.Clear();
        guessed = [0];
        opening = true;
        stack.VerticalAlignment = VerticalAlignment.Stretch;
        if (t.Messages.Count == 0)
        {
            builtCount = 0;
            stack.Children.Add(EmptyFor?.Invoke(t) ?? Empty());
            return;
        }
        whoseShown = WhoseNow(t);
        GuessAll(t);
        int from = EndFrom();
        if (from > 0) stack.Children.Add(Gap(t, 0, from, Guess(0, from)));
        for (int i = from; i < t.Messages.Count; i++) Put(t, i, stack.Children.Count);
        if (fresh < t.Messages.Count) Rise(t, Math.Max(from, fresh));
        builtCount = t.Messages.Count;
        scroll.ScrollToEnd(); // before it is first seen; again (Opened) once what loads with it has its size
        Dispatcher.BeginInvoke(Opened, System.Windows.Threading.DispatcherPriority.Loaded);
    }

    /// How many messages the conversation had when it was last drawn.
    private int builtCount;

    /// The launcher went to another view: the messages drawn for the chat go (a long answer's documents are most of what
    /// the quick chat holds), and Show draws them again when it comes back. What Show compares against stays (the thread
    /// shown and how many of its messages were drawn).
    public void LetGo()
    {
        rise.Stop();
        pendingReply = null;
        updateFor = null; // a change still waiting has nothing left to redraw
        if (stream?.View is { Parent: Panel holder } view) holder.Children.Remove(view); // out of its message before both go
        (streamed, stream) = (null, null);
        built.Clear();
        builtText.Clear();
        cards.Clear();
        made.Clear();
        pictures.Clear();
        stack.Children.Clear();
        guessed = [0];
    }

    /// The cards of the answers drawn, by answer: they stay while the words round them are drawn again.
    private readonly Dictionary<ChatMessage, AnswerCards> cards = new();

    /// The question the conversation waits on, as it is shown; null when there is none.
    public QuestionCard? Question => shown?.Messages.LastOrDefault() is { } last && cards.TryGetValue(last, out var of) ? of.Question : null;

    /// Where a conversation went on in T3: T3로 넘김, the thread's name, 스레드 열기.
    private FrameworkElement HandoffLine(ChatHandoff h)
    {
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 2, 0, 20) };
        var g = Theme.Glyph(G.NewWindow, 11, Theme.P.TextFaint);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 1, 8, 0);
        sp.Children.Add(g);
        var said = Theme.T(Tr($"T3로 넘김, {h.Title}", $"Continued in T3, {h.Title}"), 12.5, Theme.P.TextFaint, Theme.Regular, false);
        said.VerticalAlignment = VerticalAlignment.Center;
        said.MaxWidth = 420;
        sp.Children.Add(said);
        var open = Theme.T(Tr("스레드 열기", "Open thread"), 12.5, Theme.P.TextFaint, Theme.Regular, false);
        open.VerticalAlignment = VerticalAlignment.Center;
        open.Margin = new Thickness(12, 0, 0, 0);
        open.Cursor = System.Windows.Input.Cursors.Hand;
        open.TextDecorations = Theme.LinkLine(false);
        open.MouseEnter += (_, _) => open.TextDecorations = Theme.LinkLine(true);
        open.MouseLeave += (_, _) => open.TextDecorations = Theme.LinkLine(false);
        open.MouseLeftButtonUp += (_, e) =>
        {
            OpenHandoff?.Invoke(h);
            e.Handled = true;
        };
        sp.Children.Add(open);
        return sp;
    }

    /// One message that fails to draw stands as an empty slot (logged), so the messages after it are still drawn and
    /// the thread stays in step with what was built instead of being redrawn, and failing again, on every update.
    private FrameworkElement BuildOrSkip(ChatMessage m, ChatThread t, Whose whose)
    {
        try
        {
            return Build(m, t, whose);
        }
        catch (Exception e)
        {
            Log.Error("chat message", e);
            return new Border();
        }
    }

    // the answer being streamed keeps its document between updates: only its last, still open blocks are made again
    private ChatMessage? streamed;
    private MarkdownStream? stream;

    private FrameworkElement Answer(ChatMessage m)
    {
        if (!m.Streaming)
        {
            if (ReferenceEquals(m, streamed)) (streamed, stream) = (null, null); // done: drawn whole, as any answer
            return Markdown.Render(m.Text, FollowLink, wide: true);
        }
        if (!ReferenceEquals(m, streamed)) (streamed, stream) = (m, new MarkdownStream());
        var view = Markdown.Render(m.Text, FollowLink, stream: stream, wide: true);
        if (view.Parent is Panel before) before.Children.Remove(view); // out of the message drawn before this one
        return view;
    }

    private readonly MotionTrack rise = new();

    /// The question and its first reply come in together. Follow their messages, as the first words can replace
    /// the reply's element mid-step.
    private void Rise(ChatThread t, int first)
    {
        if (!Motion.Fades) return;
        var incoming = t.Messages.Skip(first).ToArray();
        var move = Motion.Moves ? new TranslateTransform() : null;
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleY * Theme.Scale;
        rise.Play(this, Motion.EnterMs, time =>
        {
            double progress = Motion.Out(time);
            if (move is not null) move.Y = Motion.Moves ? Math.Round((1 - progress) * Motion.Step * pixels) / pixels : 0;
            foreach (var m in incoming)
            {
                if (!built.TryGetValue(m, out var row)) continue;
                row.Opacity = progress;
                if (move is null) continue;
                if (time == 1 && row.RenderTransform == move) row.ClearValue(RenderTransformProperty);
                else if (time < 1 && row.ReadLocalValue(RenderTransformProperty) == DependencyProperty.UnsetValue) row.RenderTransform = move;
            }
        }, fade: true);
    }

    // The text itself (not just its length): a correction can replace as many letters as it took out.
    private readonly record struct MessageKey(string Text, string? Status, bool Streaming, bool Error, int? Files,
        int Asks, int? Done, ApiTokens? Tokens, string? Question, bool ApprovalWait, AnswerWork? Work);

    private static MessageKey Key(ChatMessage m) => new(m.Text, m.Status, m.Streaming, m.Error, m.Files?.Count,
        m.Asks.Count, m.Done?.Count, m.Tokens, m.Question?.RequestId, m.ApprovalWait, m.Work);

    /// When just words arrive, leave the document in its row. Removing it from the tree and putting
    /// it back makes WPF lay out even the code and tables already drawn.
    private bool UpdateWords(ChatMessage m, FrameworkElement row, MessageKey previous, MessageKey key)
    {
        if (!ReferenceEquals(m, streamed) || !m.Streaming || m.Error || m.Text.Length == 0
            || stream?.View is not { } reading || reading.Parent != row || (previous with { Text = m.Text }) != key
            || m.Work is not null || m.Asks.Count != 0 || m.Question is not null || m.ApprovalWait
            || m.Files is { Count: > 0 } || m.Done is { Count: > 0 }) return false;
        try
        {
            return ReferenceEquals(reading, Markdown.Render(m.Text, FollowLink, stream: stream, wide: true));
        }
        catch (Exception e)
        {
            Log.Error("chat words", e);
            (streamed, stream) = (null, null);
            return false; // let BuildOrSkip try the whole message
        }
    }

    /// An API answer's tokens, quietly under it; the whole chat's so far in its tooltip.
    private static FrameworkElement TokensLine(ApiTokens used, ChatThread t)
    {
        var all = t.Messages.Aggregate(default(ApiTokens), (sum, x) => x.Tokens is { } n ? sum + n : sum);
        var line = Theme.T(Tr($"토큰 입력 {ApiTokens.Short(used.In)}, 출력 {ApiTokens.Short(used.Out)}", $"Tokens {ApiTokens.Short(used.In)} in, {ApiTokens.Short(used.Out)} out"),
            12.5, Theme.P.TextFaint, Theme.Regular, false);
        line.Margin = new Thickness(0, 6, 0, 0);
        line.ToolTip = Tr($"이 대화 전체 입력 {all.In:N0}, 출력 {all.Out:N0} 토큰", $"Chat total {all.In:N0} in, {all.Out:N0} out tokens");
        return line;
    }

    /// A picture decoded at the given width, or null when it is missing, unreadable or in a format this PC cannot decode
    /// (a .webp without the WebP codec): the caller draws its plain look instead, so one bad file cannot stop a chat
    /// from being drawn. `fresh`: read from the file even where WPF still has a picture of that name (a file the AI wrote
    /// again).
    internal static BitmapImage? TryLoadPicture(string path, int decodeWidth, bool fresh = false)
    {
        if (!File.Exists(path)) return null;
        try
        {
            var pic = new BitmapImage();
            pic.BeginInit();
            pic.CacheOption = BitmapCacheOption.OnLoad;
            if (fresh) pic.CreateOptions = BitmapCreateOptions.IgnoreImageCache;
            pic.DecodePixelWidth = decodeWidth;
            pic.UriSource = new Uri(path);
            pic.EndInit();
            pic.Freeze();
            return pic;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or InvalidOperationException
            or FormatException or OverflowException or System.Runtime.InteropServices.ExternalException) // FormatException: a corrupt file (FileFormatException)
        {
            Log.Error("chat picture", e);
            return null;
        }
    }

    /// An attached picture, small, opening in the default viewer.
    private static FrameworkElement Thumb(string path)
    {
        if (TryLoadPicture(path, 300) is not { } pic) return FileChip(path, true);
        var view = new RoundImage(pic, () => WideAnswer.ThumbCorners)
        {
            MaxWidth = WideAnswer.ThumbWide,
            MaxHeight = WideAnswer.ThumbTall,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = Path.GetFileName(path),
        };
        view.MouseLeftButtonUp += (_, e) =>
        {
            Launch.Open(path);
            e.Handled = true;
        };
        return view;
    }

    /// Re-renders the messages whose text or status changed (in practice: the last one).
    /// A streamed answer changes with every few words: the changes of one moment are drawn once, after the dispatcher
    /// has taken in all the pieces that arrived (Background priority), not once per piece. The launcher already paces
    /// its calls (chatTick, 50 ms); the chat window calls on every piece.
    public void Update(ChatThread t)
    {
        updateFor = t;
        if (updateQueued) return;
        updateQueued = true;
        Dispatcher.BeginInvoke(() =>
        {
            updateQueued = false;
            if (updateFor is { } u) UpdateNow(u);
        }, System.Windows.Threading.DispatcherPriority.Background);
    }

    private ChatThread? updateFor;
    private ChatMessage? pendingReply;
    private bool updateQueued;

    /// The same at once, for a caller that must have it drawn before its next frame (the launcher opening again on a
    /// chat that went on while it was hidden).
    public void UpdateNow(ChatThread t)
    {
        if (ReferenceEquals(t, shown) && t.Messages.LastOrDefault() is { } last)
        {
            if (ReferenceEquals(last, pendingReply) && !last.Streaming && !last.Error && last.Text.Length > 0)
                Announcements.Say(scroll, Tr("답변 완료", "Reply ready"), "reply");
            pendingReply = last.Streaming ? last : null;
        }
        updateFor = null; // drawn now: the change still waiting is this one
        if (!ReferenceEquals(t, shown) || stack.Children.Count == 0 || t.Messages.Count != builtCount)
        {
            Show(t);
            return;
        }
        bool atEnd = scroll.VerticalOffset >= scroll.ScrollableHeight - 48;
        var gapOf = GapsInOrder();
        for (int i = 0; i < t.Messages.Count; i++)
        {
            if (gapOf(i) is { } gap)
            {
                i = gap.To - 1; // read the whole range as it is when the reader comes near it
                continue;
            }
            var m = t.Messages[i];
            var key = Key(m);
            bool had = builtText.TryGetValue(m, out var previous);
            if (had && key == previous) continue;
            if (!built.TryGetValue(m, out var old))
            {
                Show(t); // as many messages, but another one in place of one drawn: the whole thread again
                return;
            }
            var who = WhoseNow(t);
            if (had && who == whoseShown && UpdateWords(m, old, previous, key))
            {
                builtText[m] = key;
                continue;
            }
            var el = BuildOrSkip(m, t, who);
            int at = stack.Children.IndexOf(old);
            if (at < 0) continue;
            if (rise.Running && old.Opacity < 1)
            {
                el.Opacity = old.Opacity;
                if (old.RenderTransform is TranslateTransform step) el.RenderTransform = step;
            }
            stack.Children.RemoveAt(at);
            stack.Children.Insert(at, el);
            built[m] = el;
            builtText[m] = key;
        }
        if (atEnd)
        {
            // ScrollToEnd asks for infinity: layout itself can move the view as it grows. Glide from the offset
            // before layout, unless the reader scrolled up in the meantime.
            double from = scroll.VerticalOffset;
            Dispatcher.BeginInvoke(() =>
            {
                if (ReferenceEquals(t, shown) && scroll.VerticalOffset >= from)
                    ScrollGlide.By(scroll, scroll.ScrollableHeight - from, Motion.Place, from);
            }, System.Windows.Threading.DispatcherPriority.Loaded);
        }
    }

    /// The tool the conversation's AI answers with, for the time it is not on this PC; null for an AI that needs none.
    internal SetupNeed? Need(ChatThread t) => AiModels.Provider(t.Model) is "claude" or "chatgpt" or "omp" ? new SetupNeed(host, AiModels.Provider(t.Model)) : null;

    private FrameworkElement Empty()
    {
        double left = stack.Margin.Right - stack.Margin.Left; // the middle of the view, whatever its text's margins are
        // Bloom Lens: the picture that goes with the first message, where the sparkle would be
        if (owner.AttachedImage is { } img && TryLoadPicture(img, 640) is { } pic)
        {
            var lens = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(left, 40, 0, 0) };
            var view = new Image { Source = pic, Stretch = Stretch.Uniform, MaxWidth = 380, MaxHeight = 190 };
            RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.HighQuality);
            lens.Children.Add(new SmoothBorder { Role = () => Radii.Pane, BorderBrush = Theme.P.CardLine, BorderThickness = new Thickness(1), ClipToBounds = true, Child = view, HorizontalAlignment = HorizontalAlignment.Center });
            var lt = Theme.T(Tr("이 화면에 대해 물어보세요", "Ask about this screen"), 16, Theme.P.Text, Theme.Regular, false);
            lt.HorizontalAlignment = HorizontalAlignment.Center;
            lt.Margin = new Thickness(0, 16, 0, 6);
            lens.Children.Add(lt);
            var ls = Theme.T(Tr("빈 입력에서 Enter를 누르면 화면을 설명합니다 (질문마다 사용량 1회)", "Press Enter while empty to describe the screen (1 credit per question)"), 12.5, Theme.P.TextFaint, Theme.Regular, false);
            ls.HorizontalAlignment = HorizontalAlignment.Center;
            lens.Children.Add(ls);
            return lens;
        }
        var sp = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(left, 70, 0, 0) };
        var mark = Theme.Sparkle(30, Theme.P.TextFaint);
        sp.Children.Add(mark);
        var t = Theme.T(Tr("무엇이든 물어보세요", "Ask anything"), 17, Theme.P.Text, Theme.Regular, false);
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, 16, 0, 6);
        sp.Children.Add(t);
        var s = Theme.T(Tr("최신 정보는 웹에서 찾아 답합니다. 파일은 끌어다 놓거나 Ctrl+O", "Searches the web for up-to-date answers. Drag files here or press Ctrl+O"), 12.5, Theme.P.TextFaint, Theme.Regular, false);
        s.HorizontalAlignment = HorizontalAlignment.Center;
        sp.Children.Add(s);
        if (shown is { } asked && Need(asked) is { } need)
        {
            need.Margin = new Thickness(0, NeedAbove, 0, 0);
            sp.Children.Add(need);
        }
        if (shown is { } chat && EmptyFoot?.Invoke(chat) is { } foot)
        {
            foot.Margin = new Thickness(0, FootAbove, 0, 0);
            sp.Children.Add(foot);
            t.Margin = t.Margin with { Top = FootWordsAbove };
            // in the middle of the view rather than under a fixed room, which a low window does not have
            sp.Margin = new Thickness(left, 0, 0, 0);
            stack.VerticalAlignment = VerticalAlignment.Center;
        }
        return sp;
    }

    private FrameworkElement Build(ChatMessage m, ChatThread t, Whose whose) => m.Role == "user" ? Asked(m) : Answered(m, t, whose);

    /// Whose the answers are: the model, its name as it stands over them, and what is said on the AI's mark.
    private readonly record struct Whose(string Model, string Name, string Says)
    {
        public string? Kind => AiMark.KindOf(Model);
    }

    /// As it was when the conversation was shown: an answer drawn later says the same as those drawn then, though another
    /// model may be picked by now.
    private Whose whoseShown;

    private Whose WhoseNow(ChatThread t)
    {
        var account = ChatSides.AccountFor(t, t.Model);
        string model = AiModels.IsT3(t.Model) ? host.Chats.T3.ModelLabel(t.Model)
            : (AiModels.Provider(t.Model) == "claude" ? ClaudeCatalog.Find(t.Model, account)?.Name : null) ?? AiModels.Name(t.Model, account); // the name alone, no "recommended" after it
        // with the company's name before a model's that does not say it ("Claude Sonnet")
        string name = AiMark.KindOf(t.Model) == "claude" && !model.Contains("Claude", StringComparison.OrdinalIgnoreCase) ? "Claude " + model : model;
        return new(t.Model, name, AiModels.Who(t.Model, account));
    }

    /// What a question leaves free at its left, at least.
    private const double QuestionLeft = 80;

    /// What the user said, at the right: files and pictures over the words, but a picture alone inside the bubble beside
    /// them.
    private StackPanel Asked(ChatMessage m)
    {
        var all = new StackPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(QuestionLeft, 0, 0, WideAnswer.QuestionAfter) };
        var pictures = (m.Files ?? []).Where(f => Chats.ImageType(f) is not null && File.Exists(f)).ToList();
        string? lens = m.Image is { } screen && File.Exists(screen) ? screen : null;
        FrameworkElement? inside = m.Text.Length == 0 || pictures.Count + (lens is null ? 0 : 1) != 1 ? null : Thumb(lens ?? pictures[0]);
        if (lens is not null)
        {
            var view = inside ?? Thumb(lens);
            view.ToolTip = Tr("Bloom Lens 화면", "Bloom Lens capture");
            if (inside is null) Over(view);
        }
        var files = (m.Files ?? []).Where(f => inside is null || !pictures.Contains(f)).ToList();
        if (files.Count > 0)
        {
            var wrap = new WrapPanel();
            foreach (string f in files)
            {
                var one = pictures.Contains(f) ? Thumb(f) : FileChip(f, true);
                one.Margin = new Thickness(6, 0, 0, 5);
                wrap.Children.Add(one);
            }
            Over(wrap);
        }
        if (m.Page is { } page)
        {
            string name = page.Length > 40 ? page[..40] + "…" : page;
            Over(new SmoothBorder
            {
                Background = Theme.P.Tile,
                Role = () => Radii.Control(30),
                Height = 30,
                Padding = new Thickness(8, 0, 8, 0),
                ToolTip = page,
                Child = Theme.T(Tr($"페이지, {name}", $"Page, {name}"), 13, Theme.P.TextDim, Theme.Regular),
            });
        }
        if (m.Text.Length == 0 && all.Children.Count > 0) return all;
        FrameworkElement said = ReadText.Plain(m.Text, WideAnswer.TextSize, Theme.Regular, fit: true, line: WideAnswer.QuestionLine);
        if (inside is not null)
        {
            var both = new DockPanel();
            inside.Margin = new Thickness(0, 0, WideAnswer.ThumbGap, 0);
            both.Children.Add(inside);
            said.VerticalAlignment = VerticalAlignment.Center;
            both.Children.Add(said);
            said = both;
        }
        var bubble = new SmoothBorder
        {
            Background = Theme.P.Selected,
            Role = () => WideAnswer.QuestionCorners,
            Padding = inside is null ? WideAnswer.QuestionPad : WideAnswer.ThumbPad,
            HorizontalAlignment = HorizontalAlignment.Right,
            Child = said,
        };
        all.Children.Add(bubble);
        return all;

        void Over(FrameworkElement what)
        {
            what.HorizontalAlignment = HorizontalAlignment.Right;
            what.Margin = new Thickness(0, 0, 0, 5);
            all.Children.Add(what);
        }
    }

    /// An answer: whose it is, what was read and run for it, its words, and under them what runs now, what was changed or
    /// made, and what waits for the user.
    private FrameworkElement Answered(ChatMessage m, ChatThread t, Whose whose)
    {
        var all = new StackPanel { Margin = new Thickness(0, 0, 0, WideAnswer.AnswerAfter) };
        bool copies = !m.Streaming && !m.Error && m.Text.Length > 0;
        bool earlier = !ReferenceEquals(m, t.Messages[^1]); // its copy button is an icon over it, so the talk reads on
        bool waits = m.Question is not null || m.ApprovalWait;
        all.Children.Add(WhoLine(whose, all, copies && earlier ? m.Text : null));
        bool folds = m.Work?.Words is { Length: > 0 };
        if (folds)
        {
            var fold = CardsOf(m).Fold(m.Work!, m.Tools ?? m.Done ?? []);
            fold.Margin = new Thickness(0, WideAnswer.FoldAbove, 0, m.Text.Length > 0 ? WideAnswer.After : 0);
            all.Children.Add(fold);
        }
        if (m.Text.Length > 0)
            all.Children.Add(m.Error ? ReadText.Plain(m.Text, WideAnswer.TextSize, Theme.Regular, Theme.P.Danger) : Answer(m));
        if (m.Error && AiErrors.ToolOf(m.Text) is { } tool) Add(new SetupNeed(host, tool) { HorizontalAlignment = HorizontalAlignment.Left });
        if (m.Files is { Count: > 0 } files)
        {
            Add(made[m] = new MadeFiles(files, pictures));
            LookSoon();
        }
        if (!folds && m.Done is { Count: > 0 } done)
            foreach (string d in done) all.Children.Add(DoneLine(d));
        var running = waits ? null : m.Work?.Running;
        if (running is not null) Add(CardsOf(m).Running(running));
        if (m.Work?.Changed is { } changed) Add(CardsOf(m).Changed(changed));
        var by = new WaitTone(m.Model ?? whose.Model, m.At);
        foreach (var ask in m.Asks) Add(AskCard.Make(ask, by, (yes, always) => host.Chats.Answer(t, ask, yes, always)));
        if (m.Question is { } question) Add(CardsOf(m).Ask(question, by, given => _ = Reply(t, m, question, given)));
        else
        {
            if (cards.TryGetValue(m, out var before)) before.Answered();
            if (m.ApprovalWait) Add(ApprovalCard.Make(m.Work, by, t.T3 is { ViewOnly: true }, () => T3Chats.OpenInT3(t)));
        }
        if (copies && !earlier && !waits) all.Children.Add(CopyButton(m.Text));
        if (!m.Streaming && m.Tokens is { } used) all.Children.Add(TokensLine(used, t));
        if (m.Streaming && running is null && !waits && m.Asks.Count == 0)
        {
            var status = Theme.T(m.Status ?? (m.Text.Length == 0 ? Tr("생각하는 중…", "Thinking…") : Tr("쓰는 중…", "Writing…")), WideAnswer.WhoText, Theme.P.TextFaint, Theme.Regular);
            status.Margin = new Thickness(0, all.Children.Count > 1 ? 8 : 0, 0, 0);
            all.Children.Add(status);
        }
        return all;

        void Add(FrameworkElement card)
        {
            card.Margin = new Thickness(0, all.Children.Count > 1 ? WideAnswer.CardAbove : WideAnswer.FoldAbove, 0, 0);
            all.Children.Add(card);
        }
    }

    /// A question's answers sent; where they did not get there its card takes them again.
    private async Task Reply(ChatThread t, ChatMessage m, T3Question question, IReadOnlyDictionary<string, string> given)
    {
        if (!await host.Chats.Answer(t, question, given) && cards.TryGetValue(m, out var of)) of.Question?.AskAgain();
    }

    private AnswerCards CardsOf(ChatMessage m)
    {
        if (!cards.TryGetValue(m, out var of)) cards[m] = of = new AnswerCards();
        return of;
    }

    /// Whose answer it is, over it: the AI's own mark and its model's name beside it. `copy`: an earlier answer's text,
    /// copied by an icon after the name while the pointer is over the answer.
    private static StackPanel WhoLine(Whose whose, StackPanel answer, string? copy)
    {
        var head = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, WideAnswer.WhoAfter), ToolTip = whose.Says };
        head.Children.Add(AiMark.Of(whose.Kind, WideAnswer.WhoMark));
        var who = Theme.T(whose.Name, WideAnswer.WhoText, Theme.P.TextDim, ellipsis: false);
        who.LineHeight = 20;
        who.Margin = new Thickness(WideAnswer.WhoGap, 0, 0, 0);
        head.Children.Add(who);
        if (copy is null) return head;
        var icon = Markdown.CopyIcon(copy, Tr("답변 전체 복사", "Copy Full Reply"));
        icon.Margin = new Thickness(6, -4, 0, -4); // taller than the line, which stays as it is
        icon.Visibility = Visibility.Hidden;
        answer.Background = Brushes.Transparent; // the pointer is over it between its lines too
        answer.MouseEnter += (_, _) => icon.Visibility = Visibility.Visible;
        answer.MouseLeave += (_, _) => icon.Visibility = Visibility.Hidden;
        head.Children.Add(icon);
        return head;
    }

    /// What the AI did (or was told not to) on the PC in this answer: ✓ allowed, ✕ declined; ℹ a note about its tools
    /// (an MCP server left out).
    internal static FrameworkElement DoneLine(string line)
    {
        bool ok = line.StartsWith('✓');
        var sp = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 6, 0, 0) };
        var g = Theme.Glyph(ok ? G.Check : line.StartsWith('ℹ') ? G.Info : G.Close, 10, ok ? Theme.P.Ok : Theme.P.TextFaint);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 1, 7, 0);
        sp.Children.Add(g);
        sp.Children.Add(Theme.T(line.Length > 2 ? line[2..] : line, 12.5, ok ? Theme.P.TextDim : Theme.P.TextFaint, Theme.Regular));
        return sp;
    }

    /// 복사 under a finished answer: the whole answer as written (Markdown source); "복사 완료" for a moment.
    private static FrameworkElement CopyButton(string text)
    {
        var ink = Theme.P.TextDim;
        var glyph = Theme.Glyph(G.Copy, WideAnswer.CopyGlyph, ink);
        glyph.VerticalAlignment = VerticalAlignment.Center;
        glyph.Margin = new Thickness(0, 0, WideAnswer.CopyGap, 0);
        var label = Theme.Label(Tr("복사", "Copy"), WideAnswer.CopyText, ink, inBorder: true);
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        sp.Children.Add(glyph);
        sp.Children.Add(label);
        var b = ButtonLook.Apply(new InvokeBorder(Copy)
        {
            Child = sp,
            Height = WideAnswer.CopyHeight,
            Role = () => Radii.Key,
            Padding = WideAnswer.CopyPad,
            Margin = new Thickness(0, WideAnswer.After, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            Cursor = System.Windows.Input.Cursors.Hand,
            ToolTip = Tr("답변 전체 복사 (Ctrl+Shift+C는 마지막 답변)", "Copy full reply (Ctrl+Shift+C copies the last reply)"),
        });
        System.Windows.Automation.AutomationProperties.SetName(b, Tr("답변 전체 복사", "Copy Full Reply"));
        b.TakePointer();
        b.TakeKeyboard();
        return b;

        void Copy()
        {
            Launch.Copy(text);
            label.Text = Tr("복사 완료", "Copied");
            Announcements.Say(label, label.Text, "copy");
            var t = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(1300) };
            t.Tick += (_, _) =>
            {
                t.Stop();
                label.Text = Tr("복사", "Copy");
            };
            t.Start();
        }
    }

    public List<ActionItem> Actions(ChatThread? t)
    {
        var list = new List<ActionItem>
        {
            new() { Title = Tr("보내기", "Send"), Keys = "Enter", Glyph = G.Send, StayOpen = true, Run = owner.SendChat },
            new() { Title = Tr("파일과 사진 첨부", "Attach files or images"), Keys = "Ctrl+O", Glyph = G.Paste, StayOpen = true, Run = owner.PickFiles },
            new() { Title = Tr("새 대화", "New chat"), Keys = "Ctrl+N", Glyph = G.Add, StayOpen = true, Run = () => owner.ShowChat(host.Chats.New()) },
            new() { Title = Tr("대화 목록", "Chat history"), Keys = "Ctrl+L", Glyph = G.History, StayOpen = true, Run = owner.ShowThreads },
            new() { Title = Tr("모델과 생각 수준 선택", "Select model and thinking effort"), Keys = "Ctrl+M", Glyph = G.Model, StayOpen = true, Run = owner.PickModel },
            new() { Title = t is not null && AiModels.IsT3(t.Model) ? "T3, " + Tr("AI 계정", "AI Accounts") : Tr($"{AiModels.NextSideName(t?.Model ?? AiModels.DefaultModel())}로 바꾸기", $"Switch to {AiModels.NextSideName(t?.Model ?? AiModels.DefaultModel())}"), Keys = "Ctrl+Shift+M", Glyph = G.Chat, StayOpen = true, Run = owner.SwitchProvider },
            new() { Title = Tr("생각 수준 바꾸기", "Cycle thinking effort"), Keys = "Ctrl+E", Glyph = G.Bulb, StayOpen = true, Run = owner.CycleEffort },
        };
        if (t?.Messages.LastOrDefault(x => x.Role == "assistant" && x.Text.Length > 0) is { } last)
            list.Add(new ActionItem { Title = Tr("마지막 답변 복사", "Copy last reply"), Keys = "Ctrl+Shift+C", Glyph = G.Copy, StayOpen = true, Run = () => { Launch.Copy(last.Text); owner.ShowToast(Tr("답변 복사 완료", "Reply copied")); } });
        if (t?.Busy == true) list.Insert(0, new ActionItem { Title = Tr("답변 멈추기", "Stop generating"), Keys = "Ctrl+.", Glyph = G.Stop, StayOpen = true, Run = () => host.Chats.Stop(t) });
        if (t?.Messages.LastOrDefault()?.Asks.FirstOrDefault() is { } ask)
        {
            list.Insert(0, new ActionItem { Title = Tr($"거절: {ask.Says}", $"Deny: {ask.Says}"), Glyph = G.Close, StayOpen = true, Run = () => host.Chats.Answer(t, ask, false) });
            list.Insert(0, new ActionItem { Title = Tr($"허용: {ask.Says}", $"Allow: {ask.Says}"), Glyph = G.Shield, StayOpen = true, Run = () => host.Chats.Answer(t, ask, true) });
        }
        if (t is not null && host.Chats.IsLive(t))
            list.Add(new ActionItem { Title = Tr("세션 종료, 새 대화 열기", "End session and start new chat"), Glyph = G.Stop, StayOpen = true, Run = () => { host.Chats.EndSession(t); owner.ShowChat(host.Chats.New()); } });
        if (t is { Messages.Count: > 0 })
            list.Add(new ActionItem { Title = Tr("이 대화 삭제", "Delete this chat"), Glyph = G.Delete, Danger = true, StayOpen = true, Run = () => { host.DeleteThread(t); owner.ShowChat(host.Chats.New()); } });
        return list;
    }
}
