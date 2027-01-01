using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

internal static class Theme
{
    public static readonly Palette P = new();
    /// Windows' own UI fonts: hinted, so with TextFormattingMode.Display (every window) small text stays sharp on 100% screens.
    public static readonly FontFamily Sans = new("Segoe UI, Segoe UI Emoji, Segoe UI Symbol, " + Cjk);
    public static readonly FontFamily Mono = new("Cascadia Mono, Consolas, " + Cjk);

    /// Hangul, kana and Han characters: the interface language's own font first (a Japanese or Chinese character
    /// drawn from a Korean font takes the Korean shape).
    private static string Cjk => Core.Lang.Code switch
    {
        "ja" => "Yu Gothic UI, Meiryo UI, Malgun Gothic",
        "zh" => "Microsoft YaHei UI, Malgun Gothic",
        _ => "Malgun Gothic",
    };
    public static readonly FontFamily IconFont = new("Segoe Fluent Icons, Segoe MDL2 Assets");

    public static event Action? Changed;

    /// How often Changed was raised after the start's own Apply. What is kept out of sight compares it with what it was
    /// when it last showed: a change back and forth in between counts too, which comparing the style would not tell.
    public static int Changes { get; private set; } = -1;

    /// 설정 > 테마 > 글자와 창 크기 (Ctrl+= / Ctrl+- in the launcher): the launcher, its tools, the chat and settings windows draw
    /// their content through this one transform, and their window sizes follow it.
    public static readonly ScaleTransform Zoom = new(1, 1);
    public static readonly double[] Scales = { 0.8, 0.9, 1.0, 1.1, 1.25, 1.5, 1.75, 2.0, 2.25 };
    public static double Scale => Zoom.ScaleX;

    /// The scale changed: (old, new).
    public static event Action<double, double>? ScaleChanged;

    /// At start: the scale the settings keep.
    public static void InitScale() => Zoom.ScaleX = Zoom.ScaleY = Math.Clamp(Core.Settings.Current.Scale, Scales[0], Scales[^1]);

    public static void SetScale(double s)
    {
        s = Math.Clamp(Math.Round(s, 2), Scales[0], Scales[^1]);
        double old = Scale;
        Core.Settings.Current.Scale = s;
        Core.Settings.Save();
        if (Math.Abs(old - s) < 0.001) return;
        Zoom.ScaleX = Zoom.ScaleY = s;
        ScaleChanged?.Invoke(old, s);
    }

    /// One step up or down the scales (Ctrl+= / Ctrl+-).
    public static void StepScale(int d)
    {
        int i = Array.FindIndex(Scales, x => x >= Scale - 0.001);
        SetScale(Scales[Math.Clamp((i < 0 ? 2 : i) + d, 0, Scales.Length - 1)]);
    }

    internal static Rect NormalBounds(Window w) => w.RestoreBounds;

    /// A window's content at Bloom's scale: its size (and least size) grow with it, now and on every change, and neither is
    /// ever more than its monitor has room for.
    public static void Scaled(Window w, FrameworkElement content)
    {
        content.LayoutTransform = Zoom;
        var least = new Size(w.MinWidth, w.MinHeight);
        Resize(w, least, 1, Scale);
        w.SourceInitialized += (_, _) =>
        {
            // A saved manual placement may deliberately span two monitors.
            if (w.WindowStartupLocation != WindowStartupLocation.Manual || w is Launcher) Resize(w, least, Scale, Scale);
        };
        if (w is not Launcher) OnMonitor.Follow(w);
        void OnScale(double from, double to)
        {
            // The visible launcher places both edges in one call. Setting Width first here
            // would lay out the new scale at the old height and dismiss a page that still fits.
            if (w is not Launcher { IsShowing: true }) Resize(w, least, from, to);
        }
        ScaleChanged += OnScale;
        w.Closed += (_, _) => ScaleChanged -= OnScale;
    }

    private static void Resize(Window w, Size least, double from, double to)
    {
        if (from != to && w is not Launcher && w.WindowState == WindowState.Normal &&
            SnapZoom.Handled(w, least, from, to)) return;
        double k = to / from;
        // Even the minimum at 225% can exceed a whole screen. Keep the original minimum for the
        // way back: multiplying the clipped one would let a 700-wide page shrink below 700 at 100%.
        var room = OnMonitor.Work(w);
        // Read both dimensions before the new minimum can change the live size.
        var restore = w is not Launcher && w.WindowState != WindowState.Normal
            ? w.RestoreBounds : Rect.Empty;
        double wide = restore.IsEmpty ? w.Width : restore.Width;
        double high = restore.IsEmpty ? w.Height : restore.Height;
        var width = Zoomed(wide, least.Width, k, to, room?.Width);
        var height = Zoomed(high, least.Height, k, to, room?.Height);
        bool cut = width.size < wide * k - 0.5 || height.size < high * k - 0.5;
        (w.MinWidth, w.MinHeight) = (width.min, height.min);
        if (!double.IsNaN(width.size)) w.Width = width.size;
        if (!double.IsNaN(height.size)) w.Height = height.size;
        if (!restore.IsEmpty && room is { } area)
        {
            var fit = OnMonitor.Within(area, new Rect(restore.Left, restore.Top, width.size, height.size));
            (w.Left, w.Top) = (fit.Left, fit.Top);
            return;
        }
        if (k > 1 || cut) w.Dispatcher.BeginInvoke(() => OnMonitor.Keep(w), System.Windows.Threading.DispatcherPriority.Background);
    }

    internal static (double min, double size) Zoomed(double size, double least, double change, double scale, double? room)
    {
        double limit = room ?? double.PositiveInfinity;
        double min = Math.Min(least * scale, limit);
        return (min, Math.Clamp(size * change, min, limit));
    }

    /// Transparency effects on → glass under our tint; off → a solid background. Off too where Windows keeps its own
    /// glass off (Native.SystemEffects: high contrast, a remote desktop, energy saver).
    public static bool Acrylic { get; private set; } = true;

    // XAML add-ons also run on Windows versions without the WPF window backdrop.
    internal static bool GlassAllowed { get; private set; }

    /// Windows can change app mode without changing glass, including while Bloom is hidden.
    public static void SystemChanged()
    {
        Motion.Refresh();
        string setting = Core.Settings.Current.Theme;
        if (Native.SystemEffects.GlassAllowed() != GlassAllowed || P.ContrastTheme != SystemParameters.HighContrast ||
            (!P.ContrastTheme && setting is not ("dark" or "light") && Core.SystemTheme.Dark(setting) != P.Dark) ||
            (P.ContrastTheme && (P.Solid.Color != SystemColors.WindowColor || P.Text.Color != SystemColors.WindowTextColor ||
                P.Main.Color != SystemColors.HighlightColor || P.MainInk.Color != SystemColors.HighlightTextColor)))
            Apply(setting);
    }

    public static FontWeight Regular => FontWeights.Normal;
    public static FontWeight Medium => Regular;
    public static FontWeight Semi => FontWeights.SemiBold;

    public static void Apply(string setting)
    {
        bool dark = SystemParameters.HighContrast ? Accents.Luminance(SystemColors.WindowColor) < Accents.Luminance(SystemColors.WindowTextColor) : Core.SystemTheme.Dark(setting);
        GlassAllowed = Native.SystemEffects.GlassAllowed();
        Acrylic = GlassAllowed && Environment.OSVersion.Version.Build >= 22621;
        P.Apply(dark, Accents.Current);
        // a ResourceDictionary freezes what it holds, so the scroll thumb gets a fresh copy each time
        if (Application.Current is { } app)
        {
            app.Resources["AL.Thumb"] = P.Thumb.CloneCurrentValue();
            // once: each change of a resource goes through every window's elements
            if (!app.Resources.Contains(ScrollRoom)) app.Resources[ScrollRoom] = ScrollMargin;
            if (!app.Resources.Contains(typeof(ToolTip))) app.Resources[typeof(ToolTip)] = TipCard.Make();
            CutWords.Follow();
        }
        Changes++;
        Changed?.Invoke();
    }

    /// The room round a scroll bar (Launcher.ThinScroll reads it by this name): of its own in what has round corners
    /// (ContentCard).
    public const string ScrollRoom = "AL.ScrollRoom";
    internal static readonly Thickness ScrollMargin = new(0, 6, 2, 6);

    /// The glass transparency changed (설정 > 테마 > 창 투명도): the glass under every window, and the cards on it.
    public static void FollowGlass()
    {
        OwnGlass.Follow();
        P.FollowGlass();
    }

    // ── text helpers ────────────────────────────────────────────────────────────────────────────
    /// A link keeps the ink of the line it is part of. Only its underline changes.
    public static TextDecorationCollection LinkLine(bool hot, Palette? look = null)
    {
        look ??= P;
        return
        [
            new TextDecoration(TextDecorationLocation.Underline, new Pen(hot ? look.Text : look.EdgeStrong, 1), 0,
                TextDecorationUnit.Pixel, TextDecorationUnit.Pixel),
        ];
    }

    public static TextBlock T(string text, double size, Brush color, FontWeight? weight = null, bool ellipsis = true) =>
        Set(new TextBlock { VerticalAlignment = VerticalAlignment.Center }, text, size, color, weight, ellipsis);

    /// The title of a group over what it names, as the style writes them: `quiet` is its place's ink where they are quieter
    /// than the words under them.
    public static TextBlock Title(string text, double size, Brush quiet)
    {
        var words = StyleForm.Now.Words;
        return T(text, size, words.TitleFull ? P.Text : quiet, words.Title);
    }

    /// A one-line control label with its ink in the middle of its box (InkText): its own, or with `inBorder` the nearest
    /// Border's, whose padding (uneven too) then stays as it is and so does the Border's height.
    public static TextBlock Label(string text, double size, Brush color, FontWeight? weight = null, bool ellipsis = false, bool inBorder = false) =>
        Set(new InkText { InBorder = inBorder }, text, size, color, weight, ellipsis);

    private static TextBlock Set(TextBlock t, string text, double size, Brush color, FontWeight? weight, bool ellipsis)
    {
        t.Text = text;
        t.FontFamily = Sans;
        t.FontSize = size;
        t.FontWeight = weight ?? Regular;
        t.Foreground = color;
        t.TextTrimming = ellipsis ? TextTrimming.CharacterEllipsis : TextTrimming.None;
        return t;
    }

    /// An icon glyph, its ink centred where it is centred (InkGlyph).
    public static TextBlock Glyph(char g, double size, Brush color) => new InkGlyph
    {
        Text = g.ToString(),
        FontFamily = IconFont,
        FontSize = size,
        Foreground = color,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    // ── the mark: a line and a caret ("한 줄에서 시작") ─────────────────────────────────────────
    /// The four-point sparkle used for AI (vector, so it stays crisp at any size).
    public static Geometry SparkleGeometry()
    {
        var g = Geometry.Parse("M 12,1.5 C 12.9,7.4 16.6,11.1 22.5,12 C 16.6,12.9 12.9,16.6 12,22.5 C 11.1,16.6 7.4,12.9 1.5,12 C 7.4,11.1 11.1,7.4 12,1.5 Z");
        g.Freeze();
        return g;
    }

    public static FrameworkElement Sparkle(double size, Brush fill) => new System.Windows.Shapes.Path
    {
        Data = SparkleGeometry(),
        Fill = fill,
        Width = size,
        Height = size,
        Stretch = Stretch.Uniform,
        VerticalAlignment = VerticalAlignment.Center,
        HorizontalAlignment = HorizontalAlignment.Center,
    };

    /// Bloom's mark at `size` px: a cherry blossom, five broad petals with notched tips around a rose
    /// centre, on a dark rose-tinted tile. The petals nearly touch, so at 16 px the flower stays one
    /// shape (the thin teardrop petals before it read as an asterisk). tools\make_icon.ps1 draws the
    /// same for Assets\icon.ico.
    public static DrawingVisual MarkVisual(double size, bool tile = true)
    {
        var v = new DrawingVisual();
        using var dc = v.RenderOpen();
        double s = size;
        // the settings' accent (the dark theme's tone, as the tile is dark): Rose is the mark as drawn; another colour
        // turns the tile and the petals to its hue (gray drops it, like the neutrals of the UI) and the centre to the accent
        var a = Accents.Current is { Key: not "rose" } x ? x : null;
        Color Tint(Color c)
        {
            if (a is null) return c;
            var (_, sat, l) = Hsl.From(c);
            return Hsl.To(c.A, a.Hue, a.Gray ? 0 : sat, l);
        }
        if (tile)
        {
            var bg = new LinearGradientBrush(Tint(Color.FromRgb(0x2E, 0x25, 0x29)), Tint(Color.FromRgb(0x12, 0x0E, 0x10)), 90);
            dc.DrawRoundedRectangle(bg, null, new Rect(0, 0, s, s), s * 0.23, s * 0.23);
        }
        var white = new SolidColorBrush(Tint(Color.FromRgb(0xF1, 0xEC, 0xEE)));
        var rose = new SolidColorBrush(a is null ? Color.FromRgb(0xFF, 0x7A, 0x9E) : Accents.Swatch(a, true));
        Flower(dc, s, new Point(s / 2, s * MarkCentreY), white, rose); // the flower's box (one petal up) centred on the tile
        return v;
    }

    /// The mark's flower alone, filling a box of `size` px, for the window itself: pale petals in the dark theme, the
    /// accent's in the light one, where pale ones would not show; its centre is a hole in the window's colour.
    public static DrawingVisual FlowerVisual(double size)
    {
        var v = new DrawingVisual();
        using var dc = v.RenderOpen();
        double s = size / FlowerSpan;
        Flower(dc, s, new Point(size / 2, size / 2 + s * (MarkCentreY - 0.5)), P.Dark ? P.Text : P.Accent, P.Solid);
        return v;
    }

    /// The five petals about `centre` and the dot on them, in units of a mark `s` large.
    private static void Flower(DrawingContext dc, double s, Point centre, Brush petals, Brush dot)
    {
        var petal = MarkPetal(s, centre.X, centre.Y);
        for (int i = 0; i < 5; i++)
        {
            dc.PushTransform(new RotateTransform(i * 72, centre.X, centre.Y));
            dc.DrawGeometry(petals, null, petal);
            dc.Pop();
        }
        double r = Math.Max(1.5, s * MarkCentreR);
        dc.DrawEllipse(dot, null, centre, r, r);
    }

    // The mark's measures in units of its size; tools\make_icon.ps1 uses the same numbers. FlowerSpan: how wide its
    // flower is.
    private const double MarkCentreY = 0.5273, MarkCentreR = 0.0586, FlowerSpan = 0.77;

    /// One petal of the mark pointing up from (cx, cy): a narrow base at the centre, broad sides and a
    /// V notch in the tip, drawn as the right half and its mirror.
    private static StreamGeometry MarkPetal(double s, double cx, double cy)
    {
        Point P(double x, double y) => new(cx + x * s, cy + y * s);
        const double baseY = -0.0195, side = 0.1328, tip = -0.3828, notchX = 0.0586, notchTopY = -0.379, notchY = -0.3313;
        var petal = new StreamGeometry();
        using (var g = petal.Open())
        {
            g.BeginFigure(P(0, baseY), true, true);
            g.BezierTo(P(0.0586, -0.043), P(side, -0.1608), P(side, -0.2527), true, true);
            g.BezierTo(P(side, -0.3292), P(0.093, tip), P(notchX, notchTopY), true, true);
            g.LineTo(P(0, notchY), true, false);
            g.LineTo(P(-notchX, notchTopY), true, false);
            g.BezierTo(P(-0.093, tip), P(-side, -0.3292), P(-side, -0.2527), true, true);
            g.BezierTo(P(-side, -0.1608), P(-0.0586, -0.043), P(0, baseY), true, true);
        }
        petal.Freeze();
        return petal;
    }
}
