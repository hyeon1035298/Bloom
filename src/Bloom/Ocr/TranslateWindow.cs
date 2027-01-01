using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shell;
using System.Windows.Threading;
using Bloom.Ai;
using Bloom.App;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The translation of screen text in a small Bloom panel. Once: the picked text, translated once.
/// Live: the same screen area is read again every LiveSeconds (Windows OCR, local) and only text
/// that changed and then held still for one more reading is sent for translation — each send is one
/// Claude / ChatGPT call, counted in the model's tooltip. The panel is left out of screen captures, so it can
/// sit over the text it translates. With an area, the translation also lies over the original text
/// (제자리 번역, TranslateWindow.Covers.cs), and live translation draws a line round the area.
internal sealed partial class TranslateWindow : Window
{
    private readonly Host host;
    private readonly ScreenRect area;
    private readonly bool live;
    private readonly bool covered;
    private readonly SmoothBorder frame;
    private readonly TextBox output;
    private readonly TextBlock source;
    private readonly PartsText status;
    private readonly WorkLine work = new();
    private readonly DispatcherTimer tick = new();
    private readonly LanguageMenu menu = new();
    private CancellationTokenSource? running;
    private string text = ""; // what is being shown translated
    private string? lastPixels;
    private bool closed;
    private byte[]? grabbed; // the area's pixels: one array, filled again by every reading
    private string? readIn; // the language the last reading was read in (OcrOutput.Language)
    private int calls;
    private bool paused, reading;
    private int readGen; // a pause or a fresh reading invalidates even an OCR or grab already in flight
    private bool settleNow; // the reading language changed: the next reading is translated without waiting for a second
    private bool placing; // the first Place is moving the panel: a change of scale on the way is its own
    private ScreenRect placed; // where Place put the panel (physical pixels)

    /// `text` translated by the AI (with `first`, the OCR's reading it came from), or `picture`, the area's pixels, read
    /// and translated whichever way is set (Google 렌즈 needs no reading first); live reads the area itself.
    public TranslateWindow(Host host, ScreenRect area, string? text, bool live, OcrReading? first = null, byte[]? picture = null, bool covered = false)
    {
        this.host = host;
        this.area = area;
        this.live = live;
        this.covered = covered;
        // Keep the covered pixels even if the very first reading fails, before Have runs.
        if (covered) readPixels = first?.Pixels ?? picture;
        Title = live ? Tr("Bloom 실시간 번역", "Bloom Live Translation") : Tr("Bloom 번역", "Bloom Translation");
        // live is its head alone: the translation lies over the text, and the panel only says how it goes
        Width = live ? LiveWidth : OnceWidth;
        Height = live ? LiveHeight : 284;
        MinWidth = live ? LiveMinWidth : 300;
        MinHeight = live ? LiveHeight : 220;
        if (live) MaxHeight = LiveHeight;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = !live;
        WindowStartupLocation = WindowStartupLocation.Manual;
        GlassFrame.Prepare(this);

        var grid = new Grid();
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(GlassFrame.HeadHeight) });
        grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(PartLine.Thick) });
        var buttons = new StackPanel();
        var head = GlassFrame.Head(G.Page, live ? Tr("실시간 번역", "Live Translation") : Tr("번역", "Translation"), buttons, out var name);
        buttons.Children.Add(GlassFrame.HeadButton(G.Close, Tr("닫기", "Close") + " (Esc)", Close));
        grid.Children.Add(head);

        var line = new Grid();
        line.Children.Add(new PartLine());
        line.Children.Add(work);
        Grid.SetRow(line, 1);
        grid.Children.Add(line);

        // body: the translation large, the original small under it
        output = new TextBox
        {
            IsReadOnly = true,
            TextWrapping = TextWrapping.Wrap,
            FontFamily = Theme.Sans,
            FontSize = 15,
            Foreground = Theme.P.Text,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Template = Launcher.BareTextBox(),
        };
        source = Theme.T("", TextSize.Aside, Theme.P.TextFaint, Theme.Regular, false);
        source.TextWrapping = TextWrapping.Wrap;
        source.Margin = new Thickness(0, 10, 0, 0);
        status = new PartsText(Theme.T("", TextSize.Aside, Theme.P.TextOnFrame), StatusLine);
        if (live)
        {
            // Live is a single draggable line. Short names yield before an action disappears.
            var lineUp = new DockPanel();
            head.Children.Remove(name);
            lineUp.Children.Add(name);
            DockPanel.SetDock(actionsBar, Dock.Right);
            lineUp.Children.Add(actionsBar);
            WindowChrome.SetIsHitTestVisibleInChrome(actionsBar, true);
            WindowChrome.SetIsHitTestVisibleInChrome(chips, true);
            chips.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
            DockPanel.SetDock(chips, Dock.Right);
            lineUp.Children.Add(chips);
            status.VerticalAlignment = VerticalAlignment.Center;
            status.Margin = new Thickness(10, 2 * StatusDrop, 0, 0);
            WindowChrome.SetIsHitTestVisibleInChrome(status, true);
            status.MouseLeftButtonDown += (_, _) => DragMove();
            lineUp.Children.Add(status);
            head.Children.Add(lineUp);
        }
        else
        {
            grid.RowDefinitions.Add(new RowDefinition());
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var body = new StackPanel { Margin = new Thickness(18, 14, 18, 14) };
            body.Children.Add(output);
            body.Children.Add(source);
            body.Children.Add(failure);
            var scroll = new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Template = Launcher.ThinScroll(), Focusable = false };
            var card = new ContentCard(new Thickness(GlassFrame.CardEdge, 0, GlassFrame.CardEdge, 0)) { Child = scroll };
            Grid.SetRow(card, 2);
            grid.Children.Add(card);
            toast = new ToastCard { Margin = new Thickness(0, 0, 0, GlassFrame.CardEdge) };
            Grid.SetRow(toast, 2);
            grid.Children.Add(toast);
            var foot = Foot(body);
            Grid.SetRow(foot, 3);
            grid.Children.Add(foot);
        }

        frame = new SmoothBorder { Child = grid };
        Content = frame;

        tick.Interval = TimeSpan.FromSeconds(Math.Clamp(Settings.Current.LiveSeconds, 0.8, 10));
        tick.Tick += async (_, _) => await Read();
        PreviewKeyDown += OnKey;
        CloseKey.On(this);
        menu.Closed += MenuClosed;
        models.Closed += () =>
        {
            if (modelChip is not null) modelChip.Held = false;
        };
        SourceInitialized += (_, _) =>
        {
            IntPtr h = new WindowInteropHelper(this).Handle;
            Glass.ToolWindow(this);
            // never in a screen capture: neither in our own live readings nor in anyone's screenshots
            Win32.HideFromCapture(h);
            Paint();
            Glass.CloakFirstFrame(this);
            if (Left > -30000) // QA pictures stay off-screen
            {
                placing = true;
                Place(h);
                placing = false;
            }
            ShowOverlay(); // shown before the panel: the panel stays above it
        };
        // Place sizes the panel for the area's monitor; brought there from a monitor of another scale, WPF resizes it by
        // the ratio as well: put back where Place put it, once (dragged to another monitor later, it keeps its size in
        // DIPs as WPF sizes it, and a put-back done once can't go back and forth between two monitors)
        DpiChanged += (_, _) =>
        {
            if (!placing) return;
            placing = false;
            Dispatcher.BeginInvoke(() => Win32.SetWindowPos(new WindowInteropHelper(this).Handle, IntPtr.Zero, placed.X, placed.Y, placed.Width, placed.Height, Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE));
        };
        Theme.Changed += Paint;
        Closed += (_, _) =>
        {
            closed = true;
            Theme.Changed -= Paint;
            tick.Stop();
            WatchCovers();
            running?.Cancel();
            menu.Close();
            models.Close();
            overlay?.Close();
        };
        if (first is not null) Take(first);
        Chrome();
        if (text is not null) _ = Translate(text, readBlocks);
        else if (picture is not null && !area.IsEmpty) OnceForQa = Once(picture);
        if (live)
        {
            Status(Tr("화면을 읽는 중…", "Reading screen…"));
            Loaded += async (_, _) =>
            {
                await Read();
                if (!closed && !paused) tick.Start();
            };
        }
    }

    private void Paint() => GlassFrame.Paint(this, frame);

    /// Under the area when there is room on its monitor, else above it, else inside its bottom edge.
    private void Place(IntPtr h)
    {
        Win32.GetCursorPos(out var cursor);
        var mon = area.IsEmpty
            ? Win32.MonitorFromPoint(cursor, Win32.MONITOR_DEFAULTTONEAREST)
            : Win32.MonitorFromPoint(new Win32.POINT { X = area.X + area.Width / 2, Y = area.Y + area.Height / 2 }, Win32.MONITOR_DEFAULTTONEAREST);
        var info = new Win32.MONITORINFO { cbSize = Marshal.SizeOf<Win32.MONITORINFO>() };
        if (!Win32.GetMonitorInfo(mon, ref info)) return;
        if (Win32.GetDpiForMonitor(mon, 0, out uint dpi, out _) != 0 || dpi == 0) dpi = 96; // failed: 100 %, never a zero-size window
        double s = dpi / 96.0;
        var wa = info.rcWork;
        if (area.IsEmpty)
        {
            // no area (from the OCR view): in the middle of the screen with the mouse
            int cw = (int)Math.Round(Width * s), ch = (int)Math.Round(Height * s);
            placed = new ScreenRect(wa.Left + (wa.Right - wa.Left - cw) / 2, wa.Top + (wa.Bottom - wa.Top - ch) / 3, cw, ch);
            Win32.SetWindowPos(h, Win32.HWND_TOPMOST, placed.X, placed.Y, cw, ch, 0);
            return;
        }
        int w = (int)Math.Round((live ? Width : Math.Clamp(area.Width / s, OnceWidth, OnceMostWidth)) * s);
        int hgt = (int)Math.Round(Height * s);
        int gap = (int)(8 * s);
        int x = Math.Clamp(area.X, wa.Left, Math.Max(wa.Left, wa.Right - w));
        int y = area.Y + area.Height + gap;
        if (y + hgt > wa.Bottom) y = area.Y - hgt - gap;
        if (y < wa.Top) y = Math.Max(wa.Top, area.Y + area.Height - hgt);
        placed = new ScreenRect(x, y, w, hgt);
        Win32.SetWindowPos(h, Win32.HWND_TOPMOST, x, y, w, hgt, live ? Win32.SWP_NOACTIVATE : 0);
    }

    private readonly ToastCard? toast;
    private readonly ChipLine chips = new() { VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel actionsBar = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Right };
    private readonly StackPanel failure = new() { Visibility = Visibility.Collapsed };

    /// At the minimum width keep both sets of keys, on two lines rather than under one another.
    private Grid Foot(FrameworkElement body)
    {
        var foot = new Grid();
        foot.ColumnDefinitions.Add(new ColumnDefinition());
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foot.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        foot.Children.Add(chips);
        foot.Children.Add(actionsBar);
        void Fit(double width, double height)
        {
            bool narrow = width < 460;
            // Even at the minimum size a short failure and both recovery actions fit together.
            bool tight = narrow && height < 260;
            double edge = tight ? 8 : 16;
            foot.Margin = new Thickness(GlassFrame.CardEdge, edge, GlassFrame.CardEdge, edge);
            double inset = tight ? 6 : 14;
            body.Margin = new Thickness(18, inset, 18, inset);
            Grid.SetRow(actionsBar, narrow ? 1 : 0);
            Grid.SetColumn(actionsBar, narrow ? 0 : 1);
            actionsBar.Margin = narrow ? new Thickness(0, ActionButton.Gap, 0, 0) : default;
        }
        Fit(Width, Height);
        SizeChanged += (_, e) => Fit(e.NewSize.Width, e.NewSize.Height);
        return foot;
    }

    private void Chrome()
    {
        chips.Children.Clear();
        LanguageChips();
        chips.Children.Add(ModelChip());
        Actions();
        Status();
    }

    private void Actions()
    {
        actionsBar.Children.Clear();
        if (live)
        {
            string name = paused ? Tr("다시 읽기", "Resume") : Tr("일시 정지", "Pause");
            var pause = ActionButton.Make(name, false, TogglePause);
            pause.ToolTip = name + " (Space)";
            ((InvokeBorder)pause).TakeKeyboard();
            actionsBar.Children.Add(pause);
            return;
        }
        bool failed = failure.Visibility == Visibility.Visible;
        if (!failed)
        {
            var retry = GlassFrame.HeadButton(G.Refresh, Tr("다시 번역", "Retranslate") + " (Ctrl+R)", Again);
            ((InvokeBorder)retry).TakeKeyboard();
            actionsBar.Children.Add(retry);
        }
        if (!area.IsEmpty) actionsBar.Children.Add(CoverButton());
        if (failed) return;
        var copy = ActionButton.Make(Tr("복사", "Copy"), true, Copy);
        copy.ToolTip = Tr("복사", "Copy") + " (Ctrl+C)";
        ((InvokeBorder)copy).TakeKeyboard();
        actionsBar.Children.Add(copy);
    }

    /// An error is not a translation: neither the Copy button nor Ctrl+C should copy it.
    private void Failed(string reason)
    {
        if (live) return;
        output.Text = "";
        output.Visibility = source.Visibility = Visibility.Collapsed;
        failure.Children.Clear();
        failure.Children.Add(Theme.T(Tr("번역하지 못했습니다.", "Could not translate."), TextSize.Row, Theme.P.Text, Theme.Semi));
        var why = Theme.T(Hangul.KeepAll(reason), TextSize.Aside, Theme.P.TextFaint, ellipsis: false);
        why.TextWrapping = TextWrapping.Wrap;
        why.Margin = new Thickness(0, 4, 0, ActionButton.Gap);
        failure.Children.Add(why);
        var steps = new StepRows(right: true) { HorizontalAlignment = HorizontalAlignment.Left };
        if (text.Length > 0)
        {
            var original = ActionButton.Make(Tr("원문 복사", "Copy Original"), false, () => CopyText(text));
            original.Margin = default;
            ((InvokeBorder)original).TakeKeyboard();
            steps.Children.Add(original);
        }
        var retry = ActionButton.Make(Tr("다시 번역", "Retranslate"), true, Again);
        retry.ToolTip = Tr("다시 번역", "Retranslate") + " (Ctrl+R)";
        retry.Margin = default;
        ((InvokeBorder)retry).TakeKeyboard();
        steps.Children.Add(retry);
        failure.Children.Add(steps);
        failure.Visibility = Visibility.Visible;
        Actions();
    }

    private void ClearFailure()
    {
        if (failure.Visibility != Visibility.Visible) return;
        failure.Visibility = Visibility.Collapsed;
        failure.Children.Clear();
        output.Visibility = source.Visibility = Visibility.Visible;
        Actions();
    }

    private void Status(string? note = null)
    {
        // the language read before how often: it changes. What the line has no room for stands in its tip
        if (note is not null) status.Say(note);
        else
        {
            var parts = WhoAndCalls();
            if (OcrLanguages.Find(readIn) is { } l) parts.Add(", " + Tr($"{l.Name}로 읽음", $"Read in {l.Name}"));
            if (live) parts.Add(paused ? Tr(", 일시 정지", ", paused") : Tr($", {tick.Interval.TotalSeconds:0.#}초마다 읽기", $", reading every {tick.Interval.TotalSeconds:0.#}s"));
            status.Say(parts);
        }
        status.ToolTip = status.Whole;
        if (modelChip is not null)
            modelChip.ToolTip = status.Whole + "\n" + (live || UseLens
                ? Tr("번역 방식 바꾸기 (AI 또는 Google 렌즈, 설정에도 저장됩니다)", "Switch translation method (AI or Google Lens, also saved in Settings)")
                : Tr("번역 엔진 바꾸기 (설정에도 저장됩니다)", "Change translation engine (also saved to Settings)"));
    }

    /// The live panel's size: its head and the line under it, wide enough for the chips and what translates how often.
    private const double LiveHeight = GlassFrame.HeadHeight + 1, LiveWidth = 700, LiveMinWidth = 480;

    /// 한 번 번역's panel is as wide as the area it lies under, no less than its foot needs for the three pickers beside the buttons.
    private const double OnceWidth = 520, OnceMostWidth = 620;

    /// The height of a line of the status where it takes two.
    private const double StatusLine = 18;

    /// How far the live row's status is moved down onto the name's baseline (DIPs; its top margin is twice this, as it is
    /// centred).
    private const double StatusDrop = 2;

    // ── work ────────────────────────────────────────────────────────────────────────────────────
    /// `blocks`: the reading's blocks, sent as numbered pieces in the same one call so each comes back for its cover.
    private async Task Translate(string what, IReadOnlyList<CoverBlock>? blocks)
    {
        if (closed || paused) return;
        running?.Cancel();
        using var cts = running = new CancellationTokenSource();
        try
        {
            ClearFailure();
            text = what;
            textBlocks = blocks;
            bool numbered = blocks is { Count: > 0 };
            // as many blocks as one call takes whole (Translator.MostText): a marker is never cut; live sends the rest
            // with the next reading
            if (numbered) blocks = blocks!.Take(TranslateSegments.Fitting(blocks!.Select(b => b.Source).ToList(), Translator.MostText)).ToList();
            foreach (var b in blocks ?? []) asked.Add(Normalize(b.Source));
            source.Text = Hangul.KeepAll(what);
            work.Working = true;
            Status(Tr("번역 중…", "Translating…"));
            string provider = Translator.Provider();
            string target = Translator.TargetFor(what, Settings.Current.TranslateTo);
            string ask = numbered ? TranslateSegments.Join(blocks!.Select(b => b.Source).ToList()) : what;
            calls++;
            var (result, error) = QaTranslate is { } fake ? await fake(ask) : await Translator.Run(ask, provider, target, cts.Token, numbered);
            if (cts.IsCancellationRequested) return;
            work.Working = false;
            if (result is not null)
            {
                var pieces = numbered ? TranslateSegments.Pieces(result, blocks!.Count) : null;
                if (pieces is not null) Log.Write($"translate: {pieces.Count(p => p is not null)} of {pieces.Length} pieces back");
                // Korean words stay whole when it wraps; when a piece didn't come back whole the answer shows here as it
                // came (its pieces that did come back still cover their blocks)
                bool whole = pieces is not null && pieces.All(p => p is not null);
                output.Text = Hangul.KeepAll(whole ? string.Join("\n", pieces!) : numbered ? TranslateSegments.Strip(result) : result);
                Learned(blocks, pieces);
                if (pieces is not null) Unask(blocks!.Where((_, i) => pieces[i] is null));
                if (live && readBlocks is { Count: > 0 } all)
                {
                    // live sends only the blocks new to it: the panel shows the whole area, each block's translation
                    // so far
                    source.Text = Hangul.KeepAll(string.Join("\n", all.Select(b => b.Source)));
                    output.Text = Hangul.KeepAll(string.Join("\n", all.Select(b => known.GetValueOrDefault(Normalize(b.Source))).OfType<string>()));
                }
            }
            else Unask(blocks ?? []);
            if (result is null && error is { Length: > 0 })
            {
                if (live)
                {
                    // no panel for it: its first line on the status line, the whole in the line's tip
                    Status(error.Split('\n')[0]);
                    status.ToolTip = error;
                    return;
                }
                Failed(error);
            }
            Status();
        }
        catch (Exception) when (cts.IsCancellationRequested)
        {
            // closed, or another call took over
        }
        catch (Exception e)
        {
            // nobody waits for this task (live reads on meanwhile): logged here, and the next reading may send again
            Log.Error("translate", e);
            if (!ReferenceEquals(running, cts)) return;
            work.Working = false;
            Unask(blocks ?? []);
            Failed(e.Message);
            Status();
        }
        finally
        {
            if (ReferenceEquals(running, cts)) running = null;
        }
    }

    // A reading from before a pause must not send anything, even if reading has already resumed.
    private bool Stale(int gen) => closed || paused || gen != readGen;

    private void CancelReading()
    {
        readGen++;
        // A cancelled request did not give an answer. Its blocks can be sent on resume
        // without losing translations already on the screen or spending a retry.
        if (running is not null && textBlocks is not null)
            foreach (var b in textBlocks)
                if (Normalize(b.Source) is var key && !known.ContainsKey(key)) asked.Remove(key);
        running?.Cancel();
        work.Working = false;
    }

    /// 다시 번역, or another target, engine or thinking level: what is shown translated, translated afresh (live, every
    /// block of the last reading).
    private void Again()
    {
        if (paused)
        {
            Forget();
            settleNow = true;
            return;
        }
        if (UseLens || (!live && text.Length == 0 && !area.IsEmpty))
        {
            Afresh(); // Lens reads and translates in one call: the picture goes again
            return;
        }
        Forget();
        if (live && readBlocks is { Count: > 0 } all) _ = Translate(string.Join("\n", all.Select(b => b.Source)), all);
        else if (text.Length > 0) _ = Translate(text, textBlocks);
    }

    /// Live: read the area when its pixels change; translate the blocks not yet translated once two readings in a row
    /// find them.
    private async Task Read()
    {
        if (closed || paused || reading || QaTranslate is not null) return;
        reading = true;
        int gen = readGen;
        try
        {
            // the grab, its hash and the upscale off the UI thread: a large area costs tens of ms every tick; `reading`
            // keeps it to one at a time, and the fields are read and written here, back on the UI thread
            ScreenRect rect = area;
            string? before = lastPixels;
            byte[]? pixels = grabbed;
            bool forOcr = !UseLens; // Google Lens is sent the pixels as they are
            var grab = await Task.Run(() => Sample(rect, before, forOcr, ref pixels));
            grabbed = pixels;
            if (Stale(gen) || grab is null || pixels is null) return;
            var (sig, ocr) = grab.Value;
            if (UseLens)
            {
                await LiveLens(sig, pixels, rect, gen);
                return;
            }
            IReadOnlyList<CoverBlock>? steady;
            if (sig != lastPixels)
            {
                // something moved: the covers over it come off at once, the others stay; then it is read
                lastPixels = sig;
                await TakeOffChanged(pixels, rect);
                if (Stale(gen)) return;
                // not made ready yet when a resume cleared lastPixels while this grab was out, or when it was made for
                // Google Lens and the way changed meanwhile
                var (big, w, h, _) = ocr ?? await Task.Run(() => ForOcr(pixels, rect));
                if (Stale(gen)) return;
                var r = await Ocr.Recognize(big, w, h, host.OcrLanguage());
                if (Stale(gen)) return;
                if (r is null)
                {
                    lastPixels = null; // read again next time: the covers it took off come back only with a reading
                    return;
                }
                // the lines of the picture the OCR read (maybe twice the area's size), the colours of the area's own pixels
                double scale = (double)w / rect.Width;
                var blocks = await Task.Run(() => CoverBlocks.Make(r.Lines, scale, pixels, rect.Width, rect.Height));
                if (Stale(gen)) return;
                var last = readBlocks;
                Have(blocks, pixels); // the covers of the blocks still there, where they are now
                if (readIn != r.Language)
                {
                    readIn = r.Language;
                    if (!work.Working) Status();
                }
                // a block is sent once two readings in a row find it: text still being typed, or a clock, never is
                var before2 = last?.Select(b => Normalize(b.Source)).ToHashSet();
                steady = settleNow ? blocks : before2 is null ? null : blocks.Where(b => before2.Contains(Normalize(b.Source))).ToList();
                settleNow = false;
            }
            else steady = readBlocks; // unchanged since it was read: all of it holds still
            // one call at a time, with only the blocks not yet translated; the next reading picks up what is new
            if (steady is null || work.Working || !Unasked(steady)) return;
            var send = steady.Where(b => !known.ContainsKey(Normalize(b.Source)) && !asked.Contains(Normalize(b.Source))).ToList();
            // not waited for: the area is read on while the answer is on its way, so a change takes its covers off and
            // the answer's covers go where the last reading found their text
            _ = Translate(string.Join("\n", send.Select(b => b.Source)), send);
        }
        catch (Exception e)
        {
            Log.Error("live translate", e);
        }
        finally
        {
            reading = false;
        }
    }

    /// The area's pixels into `pixels` (the array every reading fills again) and their hash, made ready for the OCR only
    /// when they differ from `before` and `forOcr` (the AI way: the OCR reads them); null when the screen can't be read.
    /// Runs on a worker: touches nothing of the window.
    private static (string sig, (byte[] bgra, int width, int height, double scale)? ocr)? Sample(ScreenRect rect, string? before, bool forOcr, ref byte[]? pixels)
    {
        if (!ScreenGrab.Grab(rect, ref pixels)) return null;
        string sig = Hash(pixels, rect);
        return (sig, sig == before || !forOcr ? null : ForOcr(pixels, rect));
    }

    /// The area's pixels (the first Width × Height × 4 bytes of `pixels`) as one hash: what tells a change of the screen.
    private static string Hash(byte[] pixels, ScreenRect rect) =>
        Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(pixels.AsSpan(0, rect.Width * rect.Height * 4)));

    /// The grabbed pixels as the OCR takes them: upscaled, or a copy of the area's own when they are read at their size
    /// (the array they were grabbed into is filled again by the next reading, and may be longer than the area).
    private static (byte[] bgra, int width, int height, double scale) ForOcr(byte[] pixels, ScreenRect rect)
    {
        var ocr = ScreenGrab.ForOcr(pixels, rect.Width, rect.Height);
        return ReferenceEquals(ocr.bgra, pixels) ? (pixels.AsSpan(0, rect.Width * rect.Height * 4).ToArray(), ocr.width, ocr.height, ocr.scale) : ocr;
    }

    private static string Normalize(string s) => string.Join(" ", s.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));

    private void TogglePause()
    {
        paused = !paused;
        WatchCovers();
        if (paused)
        {
            tick.Stop();
            CancelReading();
            Covers(); // nothing reads the screen now: what the covers lie on may change unseen
        }
        else
        {
            lastPixels = null;
            Unseen(); // back once the first reading finds their text where it is now
            tick.Start();
        }
        Chrome();
    }

    private void Copy()
    {
        if (output.Text.Length == 0 || failure.Visibility == Visibility.Visible) return;
        CopyText((output.SelectionLength > 0 ? output.SelectedText : output.Text).Replace("\u2060", "")); // without the keep-all joiners
    }

    private void CopyText(string value)
    {
        bool copied = Launch.Copy(value);
        toast?.Say(Launch.Copied(copied, Tr("복사 완료", "Copied")));
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (models.HandleKey(e.Key))
        {
            e.Handled = true;
            return;
        }
        if (menu.IsOpen) return; // its search line has the keys (Esc closes the list, not the window)
        bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0;
        switch (e.Key)
        {
            case Key.Escape:
                Close();
                break;
            case Key.C when ctrl && !live:
                Copy();
                break;
            case Key.R when ctrl && !live:
                Again();
                break;
            case Key.Space when live && Keyboard.FocusedElement is not PickChip && !TutorialParts.TakesEnter(Keyboard.FocusedElement):
                TogglePause();
                break;
            case Key.D when !live && !area.IsEmpty && Keyboard.Modifiers == ModifierKeys.None:
                ToggleCover();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    /// QA pictures: the panel with sample text, no call made.
    public void FillForQa(string original, string translated, int count)
    {
        text = original;
        source.Text = Hangul.KeepAll(original);
        output.Text = Hangul.KeepAll(translated);
        calls = count;
        Status();
    }

    public void Capture(string file)
    {
        frame.Background = Theme.P.Solid; // no acrylic in an off-screen picture
        Shots.Save(frame, file);
    }
}
