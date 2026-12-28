using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Addons;
using Bloom.Core;
using static Bloom.Ui.ArtKit;

namespace Bloom.Ui;

/// The moving picture of what an add-on does, at the start of its line on 설정 > 애드온: shapes and words drawn in code
/// in the theme's colours, an 8 s loop. The loop runs only while the line is on screen and Motion.Moves allows it, or,
/// with animations off, while the pointer is on the line (Pointed: the viewer asked to see it, from the start);
/// otherwise the picture holds the moment that shows the add-on at work. For gives null for an add-on Bloom has no
/// picture of (its line shows its glyph).
/// It is small: words are bars, and only a figure or a button the picture is about is written, at 9 or more.
internal sealed class AddonArt : FrameworkElement
{
    public const double W = 232, H = 84;
    private const double Loop = 8;

    private enum Kind { Taskbar, AltTab, Brightness, Memory, Coffee, RunCard }

    /// The clock of the pictures that play by themselves. One for all, so the page made again at each step of a download
    /// goes on where they were; from the start when none has played for `Pause`.
    private static readonly Stopwatch together = Stopwatch.StartNew();
    private static readonly TimeSpan Pause = TimeSpan.FromSeconds(1);
    private static TimeSpan stopped = TimeSpan.MinValue;
    private static int playing;

    private readonly Kind kind;
    private readonly double still;
    private Stopwatch clock = together;
    private readonly ArtKit.Words words;
    private readonly MinimizedWatch window;
    private DispatcherTimer? timer;

    /// In a tutorial tile (Tile): it plays only while pointed at.
    private readonly bool inTile;

    private AddonArt(Kind kind, double still, bool inTile = false)
    {
        this.kind = kind;
        this.still = still;
        this.inTile = inTile;
        words = new(this);
        Width = W;
        Height = H;
        IsHitTestVisible = false;
        // a line's picture has its own round corners; a tile's is cut by the tile, which shows a part of it
        double corner = inTile ? 0 : Radii.Raised.TopLeft;
        var clip = new RectangleGeometry(new Rect(0, 0, W, H), corner, corner);
        clip.Freeze();
        Clip = clip;
        window = new MinimizedWatch(this, Run);
        Loaded += (_, _) => Run();
        Unloaded += (_, _) => Run();
        IsVisibleChanged += (_, _) => Run();
    }

    public static AddonArt? For(string id) => Make(id, false);

    private static AddonArt? Make(string id, bool inTile) => id switch
    {
        AddonProtocol.Id => new(Kind.Taskbar, 0.45, inTile),
        "alt-tab-per-monitor" => new(Kind.AltTab, 0.25, inTile),
        "brightness" => new(Kind.Brightness, 0.6, inTile),
        "memory-clean" => new(Kind.Memory, 0.6, inTile),
        "keep-awake" => new(Kind.Coffee, 0.66, inTile),
        "run-card" => new(Kind.RunCard, 0.40, inTile),
        _ => null,
    };

    /// The add-on's picture for a 178x84 tile: the same drawing at 1:1, shown through a window on its middle. It plays
    /// only while its tile is pointed at; `frozen` (QA pictures) = never, it keeps its still moment.
    public static FrameworkElement? Tile(string id, double width = 178, double height = 84, bool frozen = false)
    {
        if (Make(id, true) is not { } art) return null;
        // transparent, not empty: on its own (no tile around it) the view is what the pointer is over
        var view = new Canvas { Width = width, Height = height, ClipToBounds = true, Background = Brushes.Transparent };
        switch (art.kind)
        {
            case Kind.AltTab:
                // both monitors are the picture: all of it, made as narrow as the tile and set in its middle
                double scale = width / W;
                art.RenderTransform = new ScaleTransform(scale, scale);
                Canvas.SetTop(art, Math.Round((height - H * scale) / 2));
                break;
            case Kind.Taskbar:
                Canvas.SetLeft(art, (width - W) / 2); // the pill is in the middle
                break;
            default:
                Canvas.SetLeft(art, width - W); // the widget and its window are at the right end
                break;
        }
        view.Children.Add(art);
        if (frozen) return view;

        UIElement? over = null;
        void Enter(object s, System.Windows.Input.MouseEventArgs e) => art.Pointed = true;
        void Leave(object s, System.Windows.Input.MouseEventArgs e) => art.Pointed = false;
        view.Loaded += (_, _) =>
        {
            if (over is not null) return;
            over = view;
            for (DependencyObject? d = view; d is not null; d = VisualTreeHelper.GetParent(d))
                if (d is PictureTile tile)
                {
                    over = tile;
                    break;
                }
            over.MouseEnter += Enter;
            over.MouseLeave += Leave;
            art.Pointed = over.IsMouseOver;
        };
        view.Unloaded += (_, _) =>
        {
            if (over is null) return;
            over.MouseEnter -= Enter;
            over.MouseLeave -= Leave;
            over = null;
            art.Pointed = false;
        };
        return view;
    }

    /// The loop is running (the tests read it).
    internal bool Playing => timer is not null;

    /// A moment of the loop to show (0–1) in place of the clock: the tests' pictures.
    internal double? Hold { get; set; }

    private bool pointed;

    /// The pointer is on the picture's line (set by the line): with animations off, the loop plays while it is.
    public bool Pointed
    {
        get => pointed;
        set
        {
            if (pointed == value) return;
            pointed = value;
            Run();
        }
    }

    /// Starts the loop while the picture is on screen (its window not minimized) and things may move (or it is pointed
    /// at), and stops it otherwise.
    /// In a tile only the pointer starts it: a page of tiles would run a loop each for as long as it shows.
    private void Run()
    {
        bool moves = Motion.Moves && !inTile, go = IsLoaded && IsVisible && !window.Minimized && (moves || pointed);
        if (go && timer is null)
        {
            int fps = Settings.Current.AnimationFps > 0 ? Math.Min(Settings.Current.AnimationFps, 60) : 30;
            timer = new DispatcherTimer(DispatcherPriority.Render) { Interval = TimeSpan.FromMilliseconds(1000.0 / fps) };
            timer.Tick += (_, _) => InvalidateVisual();
            // pointed at: from the start each time
            clock = moves ? together : Stopwatch.StartNew();
            if (moves && playing++ == 0 && together.Elapsed - Pause > stopped) together.Restart();
            timer.Start();
        }
        else if (!go && timer is not null)
        {
            timer.Stop();
            timer = null;
            if (clock == together && --playing == 0) stopped = together.Elapsed;
        }
        InvalidateVisual();
    }

    // The words are laid out for the DPI they were first drawn at; on another monitor they are laid out again.
    protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
    {
        words.Forget();
        InvalidateVisual();
    }

    protected override void OnRender(DrawingContext dc)
    {
        double p = Hold ?? (timer is null ? still : clock.Elapsed.TotalSeconds % Loop / Loop);
        switch (kind)
        {
            case Kind.Taskbar: Taskbar(dc, p); break;
            case Kind.AltTab: AltTab(dc, p); break;
            case Kind.Brightness: Brightness(dc, p); break;
            case Kind.Memory: Memory(dc, p); break;
            case Kind.Coffee: Coffee(dc, p); break;
            case Kind.RunCard: RunCard(dc, p); break;
        }
    }

    // ---- the pictures. p: the share of the loop (0–1)

    /// The auto-hide island at the top of the screen; pointed at, it opens into the pill where it is, and closes again.
    private void Taskbar(DrawingContext dc, double p)
    {
        Program(dc, new Rect(20, 34, 96, 40));
        Program(dc, new Rect(126, 40, 86, 34));

        double m = K(p, (.22, 0), (.32, 1), (.64, 1), (.74, 0));
        var r = Lerp(new Rect(66, -10, 100, 30), new Rect(36, 8, 160, 26), m);
        double radius = 10 + 3 * m;
        Shadow(dc, r, radius);
        dc.DrawRoundedRectangle(B(Mix(Frame, Pane, m)), P(Edge, 1), r, radius, radius);
        double cy = (Math.Max(r.Top, 0) + r.Bottom) / 2;

        // the island: the time and a little bar
        double io = K(p, (.24, 1), (.28, 0), (.68, 0), (.72, 1));
        if (io > 0)
        {
            dc.PushOpacity(io);
            var time = Text("10:39", 9, FontWeights.SemiBold, Paper);
            double x = r.Left + r.Width / 2 - (time.Width + 8 + 24) / 2;
            dc.DrawText(time, new Point(x, cy - time.Height / 2));
            x += time.Width + 8;
            Bar(dc, new Rect(x, cy - 1.5, 24, 3), Fade(Paper, .3));
            Bar(dc, new Rect(x, cy - 1.5, 24 * .68, 3), Paper);
            dc.Pop();
        }

        // the pill: Bloom, four pinned apps and the clock
        double po = K(p, (.27, 0), (.33, 1), (.62, 1), (.67, 0));
        if (po > 0)
        {
            dc.PushOpacity(po);
            double x = r.Left + 5 + (r.Width - 36 - (5 * 13 + 4 * 6)) / 2;
            dc.DrawRoundedRectangle(B(Accent), null, new Rect(x, cy - 6.5, 13, 13), 4, 4);
            foreach (char g in new[] { '\uE8B7', '\uE767', '\uE8BD', '\uE70F' })
            {
                x += 19;
                var tile = new Rect(x, cy - 6.5, 13, 13);
                dc.DrawRoundedRectangle(B(Plane), null, tile, 4, 4);
                var gl = Glyph(g, 8, Dim);
                dc.DrawText(gl, new Point(tile.Left + (13 - gl.Width) / 2, tile.Top + (13 - gl.Height) / 2));
            }
            var clk = Text("10:39", 9, FontWeights.SemiBold, Ink);
            dc.DrawText(clk, new Point(r.Right - 9 - clk.Width, cy - clk.Height / 2));
            dc.Pop();
        }

        Pointer(dc, K(p, (.08, 160), (.20, 124), (.64, 124), (.76, 160)), K(p, (.08, 58), (.20, 12), (.64, 12), (.76, 58)));
    }

    /// Two monitors: Alt+Tab with the cursor on the left one shows the left one's windows alone, then on the right one
    /// the right's alone; each pick is its thumbnail's outline.
    private static void AltTab(DrawingContext dc, double p)
    {
        Monitor(dc, 18, new[] { new Rect(6, 6, 44, 28), new Rect(38, 20, 42, 26) },
            K(p, (.06, 0), (.10, 1), (.38, 1), (.42, 0)), p < .24 ? 0 : 1);
        Monitor(dc, 122, new[] { new Rect(5, 5, 36, 22), new Rect(44, 8, 38, 20), new Rect(20, 28, 46, 20) },
            K(p, (.52, 0), (.56, 1), (.86, 1), (.90, 0)), p < .66 ? 0 : p < .76 ? 1 : 2);
        Pointer(dc, K(p, (.42, 98), (.50, 200), (.90, 200), (.98, 98)), 56);
    }

    private static void Monitor(DrawingContext dc, double left, Rect[] windows, double shown, int pick)
    {
        // its foot and its frame, with an edge that tells them from a dark page
        dc.DrawRoundedRectangle(B(Frame), P(Edge, 1), new Rect(left + 38, 66, 16, 8), 2, 2);
        dc.DrawRoundedRectangle(B(Frame), P(Edge, 1), new Rect(left, 12, 92, 56), 5, 5);
        dc.DrawRoundedRectangle(Theme.P.ScreenDesk, null, new Rect(left + 2, 14, 88, 52), 3, 3);
        foreach (var w in windows) Program(dc, new Rect(left + 2 + w.X, 14 + w.Y, w.Width, w.Height), 3);
        if (shown <= 0) return;

        var sw = new Rect(left + 9, 28, 74, 24);
        dc.PushOpacity(shown);
        dc.PushTransform(new ScaleTransform(.94 + .06 * shown, .94 + .06 * shown, sw.Left + sw.Width / 2, sw.Top + sw.Height / 2));
        Panel(dc, sw, 5);
        int n = windows.Length;
        double tw = (sw.Width - 6 - 4 * (n - 1)) / n;
        for (int i = 0; i < n; i++)
        {
            var t = new Rect(sw.Left + 3 + i * (tw + 4), sw.Top + 3, tw, sw.Height - 6);
            dc.DrawRoundedRectangle(B(Faint), null, t, 3, 3);
            if (i == pick)
            {
                t.Inflate(.75, .75);
                dc.DrawRoundedRectangle(null, P(Accent, 1.5), t, 3.5, 3.5);
            }
        }
        dc.Pop();
        dc.Pop();
    }

    /// The brightness widget at the pill's right end opens its window: two monitors beside each other, each with its
    /// figure and an upright line; the pointer draws one up and both follow, and the widget's number with them.
    private void Brightness(DrawingContext dc, double p)
    {
        double v = K(p, (.28, 60), (.48, 85), (.80, 85), (.96, 60));
        Program(dc, new Rect(14, 12, 84, 58));
        Tray(dc, p, 0, v, 46);

        const double Top = 40, Tall = 32, Line = 45; // the lines: their top and length, and how far each is from its monitor's left
        double y = Top + Tall * (1 - v / 100);
        Fly(dc, p, 46, () =>
        {
            for (int i = 0; i < 2; i++)
            {
                double x = 105 + i * 60;
                Bar(dc, new Rect(x, 42, 24, 3), Faint);
                dc.DrawText(Text($"{Math.Round(v)}", 15, FontWeights.SemiBold, Ink), new Point(x - 1, 49));
                Bar(dc, new Rect(x + Line - 1.5, Top, 3, Tall), Faint);
                Bar(dc, new Rect(x + Line - 1.5, y, 3, Top + Tall - y), Accent);
                dc.DrawEllipse(B(Accent), P(Pane, 1.5), new Point(x + Line, y), 4.25, 4.25);
            }
        });

        const double At = 105 + 60 + Line + 1;
        Pointer(dc, K(p, (.04, 120), (.10, 150), (.18, 150), (.26, At), (.70, At), (.80, 120)),
            p is > .28 and < .70 ? y + 1 : K(p, (.04, 60), (.10, 18), (.18, 18), (.26, Top + Tall * .40 + 1), (.28, Top + Tall * .40 + 1), (.70, Top + Tall * .15 + 1), (.80, 60)));
    }

    /// The memory widget opens the cleaning window; its button drops the use, and what was freed shows.
    private void Memory(DrawingContext dc, double p)
    {
        double u = K(p, (.34, 46), (.48, 31), (.80, 31), (.96, 46));
        Program(dc, new Rect(14, 12, 84, 58));
        Tray(dc, p, 1, 60, u);

        Fly(dc, p, 47, () =>
        {
            Figure(dc, $"{Math.Round(u)}%", 104, 49);
            // how much of how much, and after the click what was freed
            double fo = K(p, (.46, 0), (.52, 1), (.72, 1), (.78, 0));
            if (fo < 1) Bar(dc, new Rect(184, 45, 32, 3), Fade(Faint, 1 - fo));
            if (fo > 0)
            {
                dc.PushOpacity(fo);
                var freed = Text(Lang.Tr("1.2 GB 비움", "1.2 GB freed"), 9, FontWeights.Normal, Dim);
                dc.DrawText(freed, new Point(216 - freed.Width, 49 - freed.Baseline));
                dc.Pop();
            }
            Ruler(dc, 104, 53, 112, u / 100);

            var button = new Rect(104, 64, 112, 12);
            dc.DrawRoundedRectangle(B(p is >= .30 and < .36 ? Mix(Plane, Accent, .3) : Plane), null, button, 4, 4);
            var spark = Text("✦", 8, FontWeights.Normal, Ink);
            dc.DrawText(spark, new Point(140, button.Top + (button.Height - spark.Height) / 2));
            Bar(dc, new Rect(151, button.Top + 4.5, 28, 3), Dim);
        });

        Pointer(dc, K(p, (.04, 120), (.10, 178), (.18, 178), (.26, 186), (.66, 186), (.80, 120)),
            K(p, (.04, 60), (.10, 18), (.18, 18), (.26, 71), (.66, 71), (.80, 60)));
    }

    /// The cup next to the clock opens its window; the switch fills the cup with the accent and keeps the computer
    /// awake until turned off, then a time is picked and what is left of it counts down.
    private void Coffee(DrawingContext dc, double p)
    {
        double fill = K(p, (.32, 0), (.42, 1), (.84, 1), (.94, 0));
        Program(dc, new Rect(14, 12, 84, 58));

        const double Wide = 4 + 27 + 5 + ClockW + 9, X = 224 - Wide;
        Panel(dc, new Rect(X, 6, Wide, 22), 11);
        if (p is >= .12 and < .76) dc.DrawRoundedRectangle(B(Plane), null, new Rect(X + 4, 8, 27, 18), 5, 5);
        Cup(dc, X + 4 + 13.5, 17, fill);
        Bar(dc, new Rect(X + 4 + 27 + 5, 15.5, ClockW, 3), Dim);

        Fly(dc, p, 47, () =>
        {
            // off, awake until turned off, then the time left
            if (p < .58) Bar(dc, new Rect(104, 42, 30 + 18 * K(p, (.32, 0), (.38, 1)), 4), p < .32 ? Faint : Ink);
            else
            {
                double left = 3600 - Math.Floor((p - .58) * Loop);
                Figure(dc, left >= 3600 ? "1:00:00" : $"{Math.Floor(left / 60):0}:{left % 60:00}", 104, 49);
            }
            double on = K(p, (.30, 0), (.35, 1));
            dc.DrawRoundedRectangle(B(Mix(Faint, Accent, on)), null, new Rect(198, 38, 18, 10), 5, 5);
            dc.DrawEllipse(B(Mix(Paper, AccentInk, on)), null, new Point(203 + 8 * on, 43), 3.5, 3.5);
            Ruler(dc, 104, 53, 112, K(p, (.56, 0), (.64, 1)));

            var row = new Rect(104, 64, 112, 12);
            const double Cell = 112 / 5.0;
            double at = K(p, (.54, 0), (.60, 2));
            dc.DrawRoundedRectangle(B(Plane), null, row, 4, 4);
            if (p >= .32) dc.DrawRoundedRectangle(B(Faint), null, new Rect(row.Left + 1 + at * Cell, row.Top + 1, Cell - 2, row.Height - 2), 3.5, 3.5);
            for (int i = 0; i < 5; i++) Bar(dc, new Rect(row.Left + i * Cell + 6, row.Top + 4.5, Cell - 12, 3), p >= .32 && Math.Abs(at - i) < .5 ? Ink : Dim);
        });

        Pointer(dc, K(p, (.04, 120), (.10, X + 16), (.18, X + 16), (.27, 207), (.40, 207), (.50, 166), (.66, 166), (.80, 120)),
            K(p, (.04, 60), (.10, 18), (.18, 18), (.27, 44), (.40, 44), (.50, 71), (.66, 71), (.80, 60)));
    }

    /// The coffee cup (open at the top, a handle on the right), filled from the bottom with the accent by `fill` (0–1).
    private static void Cup(DrawingContext dc, double cx, double cy, double fill)
    {
        double l = cx - 7, t = cy - 5, r = l + 11, b = t + 10;
        var body = new StreamGeometry();
        using (var g = body.Open())
        {
            g.BeginFigure(new Point(l, t), true, true);
            g.LineTo(new Point(l, b - 3), true, false);
            g.QuadraticBezierTo(new Point(l, b), new Point(l + 3, b), true, false);
            g.LineTo(new Point(r - 3, b), true, false);
            g.QuadraticBezierTo(new Point(r, b), new Point(r, b - 3), true, false);
            g.LineTo(new Point(r, t), true, false);
        }
        body.Freeze();
        if (fill > 0)
        {
            dc.PushClip(body);
            dc.DrawRectangle(B(Accent), null, new Rect(l, b - 10 * fill, 11, 10 * fill));
            dc.Pop();
        }
        dc.DrawGeometry(null, P(Ink, 1.1), body);
        dc.DrawRoundedRectangle(null, P(Ink, 1.1), new Rect(r - .5, t + 2, 4, 4.5), 2, 2);
    }

    /// Beside the terminal a Claude Code session runs in, its pill at the top glows while it works; an approval opens it
    /// into a card with the command, 허용 is clicked, it folds back into the pill, works on and finishes.
    private void RunCard(DrawingContext dc, double p)
    {
        double open = K(p, (.20, 0), (.28, 1), (.50, 1), (.58, 0));
        double done = K(p, (.70, 0), (.74, 1), (.93, 1), (.97, 0));

        // the terminal: its lines, the last one marked while it waits, one more once the work goes on
        var term = new Rect(14, 12, 72, 58);
        Program(dc, term);
        double lx = term.Left + 7, ly = term.Top + 9;
        foreach (double w in new[] { 40.0, 28.0 })
        {
            Bar(dc, new Rect(lx, ly, w, 3), Faint);
            ly += 8;
        }
        double wait = K(p, (.20, 0), (.24, 1), (.48, 1), (.52, 0));
        if (wait > 0) dc.DrawEllipse(B(Fade(Accent, wait)), null, new Point(lx + 1.5, ly + 1.5), 1.5, 1.5);
        Bar(dc, new Rect(lx + 6 * wait, ly, 34, 3), Faint);
        double more = K(p, (.58, 0), (.64, 1), (.93, 1), (.97, 0));
        if (more > 0) Bar(dc, new Rect(lx, ly + 8, 46, 3), Fade(Faint, more));

        // the pill as long as its words (working, then done), opening into the card
        double say = 48 - 12 * done;
        var time = Text(done > 0 ? "0:31" : $"0:{8 + (int)(p * 30):00}", 9, FontWeights.Normal, Dim);
        double pw = 3 + 12 + 5 + say + 8 + time.Width + 8;
        var card = new Rect(92, 6, 132, 60);
        var pill = new Rect(224 - pw, 8, pw, 18);
        var r = Lerp(pill, card, open);
        double radius = 9 - open;
        Panel(dc, r, radius);

        double po = K(p, (.20, 1), (.23, 0), (.52, 0), (.57, 1));
        if (po > 0)
        {
            dc.PushOpacity(po);
            // in the pill's place, which the card covers as it folds back
            double cy = pill.Top + pill.Height / 2;
            var at = new Rect(pill.Left + 3 + 12 + 5, cy - 2, say, 4);
            if (done < 1)
            {
                dc.PushOpacity(1 - done);
                Mark(dc, pill.Left + 9, cy);
                Shine(dc, at, p);
                dc.Pop();
            }
            if (done > 0)
            {
                dc.PushOpacity(done);
                Done(dc, pill.Left + 9, cy);
                Bar(dc, at, Ink);
                dc.Pop();
            }
            dc.DrawText(time, new Point(pill.Right - 8 - time.Width, cy - time.Height / 2));
            dc.Pop();
        }

        // what is in the card, inside its shape while it opens and closes
        double co = K(p, (.25, 0), (.30, 1), (.48, 1), (.52, 0));
        var allow = Text(Lang.Tr("허용", "Allow"), 9, FontWeights.SemiBold, AccentInk);
        double aw = allow.Width + 12;
        var yes = new Rect(card.Right - 6 - aw, card.Bottom - 6 - 13, aw, 13);
        if (co > 0)
        {
            dc.PushClip(new RectangleGeometry(r, radius, radius));
            dc.PushOpacity(co);
            // the head: the mark, what it asks and its time
            Mark(dc, card.Left + 11, card.Top + 11);
            Bar(dc, new Rect(card.Left + 22, card.Top + 9, 52, 4), Ink);
            var asked = Text("0:14", 9, FontWeights.Normal, Dim);
            dc.DrawText(asked, new Point(card.Right - 7 - asked.Width, card.Top + 11 - asked.Height / 2));

            Ruler(dc, card.Left + 7, card.Top + 20, card.Width - 14, .78);

            // the command in its well
            var well = new Rect(card.Left + 6, card.Top + 29, card.Width - 12, 9);
            dc.DrawRoundedRectangle(B(Plane), null, well, 3, 3);
            Bar(dc, new Rect(well.Left + 5, well.Top + 3, 20, 3), Dim);
            Bar(dc, new Rect(well.Left + 28, well.Top + 3, 34, 3), Dim);

            // the way to the terminal, 거절, and 허용, pressed once
            double press = K(p, (.44, 0), (.45, 1), (.47, 1), (.49, 0));
            Bar(dc, new Rect(card.Left + 7, yes.Top + 5, 26, 3), Faint);
            var no = new Rect(yes.Left - 4 - 26, yes.Top, 26, yes.Height);
            dc.DrawRoundedRectangle(B(Plane), null, no, 4, 4);
            Bar(dc, new Rect(no.Left + 7, no.Top + 5, 12, 3), Dim);
            dc.DrawRoundedRectangle(B(Mix(Accent, Paper, .22 * press)), null, yes, 4, 4);
            dc.DrawText(allow, new Point(yes.Left + 6, yes.Top + (yes.Height - allow.Height) / 2));
            dc.Pop();
            dc.Pop();
        }

        // the pointer comes to the corner of 허용, so its word stays in sight
        double ax = yes.Right - 4, ay = yes.Bottom - 4;
        Pointer(dc, K(p, (.28, 150), (.40, ax), (.50, ax), (.62, 150)), K(p, (.28, 64), (.40, ay), (.50, ay), (.62, 64)));
    }

    /// The session's mark: a spark in a soft round.
    private static void Mark(DrawingContext dc, double cx, double cy)
    {
        dc.DrawEllipse(B(Plane), null, new Point(cx, cy), 6, 6);
        var pen = Round(Ink, 1.1);
        for (int i = 0; i < 4; i++)
        {
            double a = i * Math.PI / 4, dx = 3.2 * Math.Cos(a), dy = 3.2 * Math.Sin(a);
            dc.DrawLine(pen, new Point(cx - dx, cy - dy), new Point(cx + dx, cy + dy));
        }
    }

    /// Done: a check in a ring, in the theme's OK colour.
    private static void Done(DrawingContext dc, double cx, double cy)
    {
        var pen = Round(Argb(Theme.P.Ok.Color), 1.1);
        dc.DrawEllipse(null, pen, new Point(cx, cy), 5, 5);
        dc.DrawLine(pen, new Point(cx - 2.3, cy + .1), new Point(cx - .6, cy + 1.8));
        dc.DrawLine(pen, new Point(cx - .6, cy + 1.8), new Point(cx + 2.4, cy - 1.6));
    }

    /// What a session is doing: a resting bar with light swept along it every 1.6 s.
    private void Shine(DrawingContext dc, Rect at, double p)
    {
        Bar(dc, at, Faint);
        double sweep = p * Loop % 1.6 / 1.6, x = at.X - 16 + (at.Width + 32) * sweep;
        var lit = Theme.P.Text.Color;
        shine ??= new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, GradientStops = { new GradientStop(), new GradientStop(lit, .5), new GradientStop(default, 1) } };
        shine.GradientStops[0].Color = shine.GradientStops[2].Color = Color.FromArgb(0, lit.R, lit.G, lit.B);
        shine.GradientStops[1].Color = lit;
        shine.StartPoint = new Point(x - 12, 0);
        shine.EndPoint = new Point(x + 12, 0);
        dc.DrawRoundedRectangle(shine, null, at, at.Height / 2, at.Height / 2);
    }

    /// The sweep's light, moved for each frame (one per picture, never frozen).
    private LinearGradientBrush? shine;

    // ---- what they share

    /// The bar that stands for the clock at a pill's end.
    private const double ClockW = 15;

    /// The right end of the pill at the top: the brightness widget, the memory widget and the clock. `on`: the widget whose
    /// window is open, the one with its number in it.
    private void Tray(DrawingContext dc, double p, int on, double bright, double use)
    {
        const double Wide = 4 + 27 + 4 + 27 + 5 + ClockW + 9, X = 224 - Wide;
        Panel(dc, new Rect(X, 6, Wide, 22), 11);
        bool lit = p is >= .12 and < .76;
        for (int i = 0; i < 2; i++)
        {
            var wd = new Rect(X + 4 + i * 31, 8, 27, 18);
            if (lit && i == on) dc.DrawRoundedRectangle(B(Plane), null, wd, 5, 5);
            Widget(dc, wd.Left + 3, 10.5, i == 0, i == 0 ? bright : use, i == on);
        }
        Bar(dc, new Rect(X + 4 + 58 + 5, 15.5, ClockW, 3), Dim);
    }

    /// A monitor filled up to its brightness, or a memory module up to its use.
    private void Widget(DrawingContext dc, double x, double y, bool monitor, double pct, bool number)
    {
        var box = new Rect(x, y, 21, 11);
        dc.PushClip(new RectangleGeometry(box, 3, 3));
        dc.DrawRectangle(B(Fade(Ink, .25)), null, new Rect(x, y, 21 * pct / 100, 11));
        dc.Pop();
        box.Inflate(-.55, -.55);
        dc.DrawRoundedRectangle(null, P(Ink, 1.1), box, 2.5, 2.5);
        if (monitor)
        {
            dc.DrawRectangle(B(Ink), null, new Rect(x + 9.5, y + 10, 2, 2.5));
            dc.DrawRoundedRectangle(B(Ink), null, new Rect(x + 6.5, y + 12, 8, 1.2), .6, .6);
        }
        else
            for (double t = x + 4; t < x + 17; t += 2.6)
                dc.DrawRectangle(B(Ink), null, new Rect(t, y + 10.5, 1.4, 2.4));
        if (!number) return;
        var n = Text($"{Math.Round(pct)}", 9, FontWeights.SemiBold, Ink);
        dc.DrawText(n, new Point(x + (21 - n.Width) / 2, y + (11 - n.Height) / 2));
    }

    /// The window a widget opens under the pill (right-aligned to it), fading and dropping in; `body` draws what is in it.
    private static void Fly(DrawingContext dc, double p, double height, Action body)
    {
        double o = K(p, (.12, 0), (.18, 1), (.72, 1), (.78, 0));
        if (o <= 0) return;
        var r = new Rect(96, 33, 128, height);
        dc.PushOpacity(o);
        dc.PushTransform(new TranslateTransform(0, -4 * (1 - o)));
        dc.PushTransform(new ScaleTransform(.96 + .04 * o, .96 + .04 * o, r.Left + r.Width * .8, r.Top));
        Panel(dc, r, 8);
        body();
        dc.Pop();
        dc.Pop();
        dc.Pop();
    }

    /// A window's figure, on a baseline.
    private void Figure(DrawingContext dc, string s, double x, double baseline)
    {
        var t = Text(s, 15, FontWeights.SemiBold, Ink);
        dc.DrawText(t, new Point(x - 1, baseline - t.Baseline));
    }

    /// A level as the add-ons draw it: strokes in a row, longer at each quarter, lit in the accent up to `share`.
    private static void Ruler(DrawingContext dc, double x, double y, double w, double share)
    {
        const int Last = 32;
        List<Rect> lit = [], rest = [];
        for (int i = 0; i <= Last; i++)
        {
            double tall = i % (Last / 4) == 0 ? 7 : 5;
            (share > 0 && i <= share * Last ? lit : rest).Add(new Rect(x + i * (w - 1) / Last, y + (7 - tall) / 2, 1, tall));
        }
        StrokeRow.Draw(dc, B(Faint), rest, .5);
        StrokeRow.Draw(dc, B(Accent), lit, .5);
    }

    /// A line with round ends: words too small to be read, a level.
    private static void Bar(DrawingContext dc, Rect r, uint argb)
    {
        double round = Math.Min(r.Width, r.Height) / 2;
        dc.DrawRoundedRectangle(B(argb), null, r, round, round);
    }

    /// A window of the add-on's, over everything.
    private static void Panel(DrawingContext dc, Rect r, double radius)
    {
        Shadow(dc, r, radius);
        dc.DrawRoundedRectangle(B(Pane), P(Edge, 1), r, radius, radius);
    }

    private static void Shadow(DrawingContext dc, Rect r, double radius) => ArtKit.Shadow(dc, r, radius, Fade(Frame, .12));

    /// Another program's window: a place where something stands, not what the picture is about.
    private static void Program(DrawingContext dc, Rect r, double radius = 5)
    {
        r.Inflate(-.5, -.5);
        dc.DrawRoundedRectangle(Theme.P.GhostFill, P(Fade(Argb(Theme.P.GhostLine.Color), .4), 1), r, radius, radius);
    }

    private static void Pointer(DrawingContext dc, double x, double y) => ArtKit.Pointer(dc, x, y, Paper, Frame, .8);

    // ---- colours: those of the desktops Bloom draws (Palette.Screens) and the text's; what is on and the levels in the accent

    private static uint Frame => Argb(Theme.P.ScreenFrame.Color);
    private static uint Pane => Argb(Theme.P.PaneBody.Color);
    private static uint Edge => Argb(Theme.P.PaneLine.Color);

    /// On a pane: a key, a well, what the pointer is on.
    private static uint Plane => Argb(Theme.P.PaneTitle.Color);

    /// The rest of a level, and words of no weight.
    private static uint Faint => Argb(Theme.P.PaneMark.Color);
    private static uint Ink => Argb(Theme.P.Text.Color);
    private static uint Dim => Argb(Theme.P.TextDim.Color);
    private static uint Paper => Argb(Palette.OffWhite);

    // ---- words, kept while the same words, size, colour and font come again

    private FormattedText Text(string s, double size, FontWeight weight, uint argb) => words.Text(s, size, weight, argb);

    private FormattedText Glyph(char g, double size, uint argb) => words.Glyph(g, size, argb);
}
