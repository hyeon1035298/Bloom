using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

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

    /// 설정 > 일반 > 크기 (Ctrl+= / Ctrl+- in the launcher): the launcher, its tools, the chat and settings windows draw
    /// their content through this one transform, and their window sizes follow it.
    public static readonly ScaleTransform Zoom = new(1, 1);
    public static readonly double[] Scales = { 0.8, 0.9, 1.0, 1.1, 1.25, 1.5 };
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

    /// A window's content at Bloom's scale: its size (and least size) grow with it, now and on every change.
    public static void Scaled(Window w, FrameworkElement content)
    {
        content.LayoutTransform = Zoom;
        double s = Scale;
        if (Math.Abs(s - 1) > 0.001) Resize(w, 1, s);
        Action<double, double> on = (o, n) => Resize(w, o, n);
        ScaleChanged += on;
        w.Closed += (_, _) => ScaleChanged -= on;
    }

    private static void Resize(Window w, double from, double to)
    {
        double k = to / from;
        if (w.MinWidth > 0) w.MinWidth *= k;
        if (w.MinHeight > 0) w.MinHeight *= k;
        if (!double.IsNaN(w.Width)) w.Width *= k;
        if (!double.IsNaN(w.Height)) w.Height *= k;
        // grown from its top-left corner, it may now reach past its monitor (onto the next one): back inside once laid out
        if (k > 1) w.Dispatcher.BeginInvoke(() => OnMonitor.Keep(w), System.Windows.Threading.DispatcherPriority.Background);
    }

    /// Transparency effects on → glass under our tint; off → a solid background. Off too where Windows keeps its own
    /// glass off (Native.SystemEffects: high contrast, a remote desktop, energy saver).
    public static bool Acrylic { get; private set; } = true;

    private static bool WantsAcrylic() =>
        Core.Settings.Current.Transparency != "off" && SystemTransparency() && !Native.SystemEffects.Off && Environment.OSVersion.Version.Build >= 22621;

    /// Windows turned its glass off or on while Bloom runs (투명 효과, high contrast, a remote desktop, energy saver):
    /// Bloom's windows follow.
    public static void SystemChanged()
    {
        if (WantsAcrylic() != Acrylic) Apply(Core.Settings.Current.Theme);
    }

    public static FontWeight Regular => FontWeights.Normal;
    public static FontWeight Medium => FontWeights.Medium;
    public static FontWeight Semi => FontWeights.SemiBold;

    private static bool SystemTransparency()
    {
        try
        {
            using var k = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return k?.GetValue("EnableTransparency") is not int v || v != 0;
        }
        catch
        {
            return true;
        }
    }

    public static void Apply(string setting)
    {
        bool dark = Core.SystemTheme.Dark(setting);
        Acrylic = WantsAcrylic();
        P.Apply(dark, Accents.Current, Core.Settings.Current.GlassTransparency, UiStyle.Dew);
        // a ResourceDictionary freezes what it holds, so the scroll thumb gets a fresh copy each time
        if (Application.Current is { } app) app.Resources["AL.Thumb"] = P.Thumb.CloneCurrentValue();
        Changed?.Invoke();
    }

    // ── text helpers ────────────────────────────────────────────────────────────────────────────
    public static TextBlock T(string text, double size, Brush color, FontWeight? weight = null, bool ellipsis = true) =>
        Set(new TextBlock { VerticalAlignment = VerticalAlignment.Center }, text, size, color, weight, ellipsis);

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
        double cx = s / 2, cy = s * MarkCentreY; // the flower's box (one petal up) centred on the tile
        var petal = MarkPetal(s, cx, cy);
        for (int i = 0; i < 5; i++)
        {
            dc.PushTransform(new RotateTransform(i * 72, cx, cy));
            dc.DrawGeometry(white, null, petal);
            dc.Pop();
        }
        double r = Math.Max(1.5, s * MarkCentreR);
        dc.DrawEllipse(rose, null, new Point(cx, cy), r, r);
        return v;
    }

    // The mark's measures in units of its size; tools\make_icon.ps1 uses the same numbers.
    private const double MarkCentreY = 0.5273, MarkCentreR = 0.0586;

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
