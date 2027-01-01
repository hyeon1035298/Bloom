using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Search;

namespace Bloom.Ui;

/// The accent's colour picker (설정 > 테마 > 직접 고른 색), for the colour the theme shown wears. On top the dark / light
/// pair, each as a small slice of Bloom on its own ground (a switch that is on, a chosen row's mark, a primary button)
/// with its contrast and whether it stands out; one that does not says why and offers 보이게 맞추기 with the colour now
/// and the colour it would become. Under them a saturation × value square and a hue strip (drag, or ←↑↓→ with Shift
/// for big steps), the HEX code, 화면에서 찍기 and the recent picks.
/// Moved follows every change as it happens; Picked says the colour is to be kept (let go, a key's pause, a code
/// applied, a pick). Both give the light theme's colour, the one the settings keep.
internal sealed class AccentPicker : Grid
{
    // the square's widest and narrowest (it gives way to the side on a narrow settings window), its height, the strip's
    private const double SquareMaxW = 420, SquareMinW = 220, SquareH = 136, StripH = 12;

    /// What the side beside the square needs (the code with 적용, 화면에서 찍기), and the gap between them.
    private const double SideMinW = 180, SideGap = 20;

    private readonly bool dark;
    private double h, s, v;
    private double squareW = SquareMaxW;
    private readonly Color first, firstDark, firstLight; // the colour it opened on and the pair kept for it
    private readonly SmoothBorder square, strip;
    private readonly Grid squarePad, stripPad;
    private readonly GradientStop squareHue;
    private readonly FrameworkElement squareThumb, stripThumb;
    private readonly SolidColorBrush squareThumbFill = new(), stripThumbFill = new();
    private readonly ColourField hex;
    private readonly Pair darkCell, lightCell;
    private readonly DispatcherTimer settle = new() { Interval = TimeSpan.FromMilliseconds(450) };

    /// The light colour, as it changes.
    public event Action<Color>? Moved;

    /// The light colour, to be kept.
    public event Action<Color>? Picked;

    /// 화면에서 찍기: a colour from the screen, or null when the pick was called off.
    public Func<Task<Color?>>? Eyedrop;

    /// 화면에서 찍기 for a picker in `w`: the window out of the way while a colour is picked from the screen, and the
    /// pick kept among the recent ones.
    internal static async Task<Color?> FromScreen(Window? w)
    {
        w?.Hide();
        try
        {
            await Task.Delay(150); // the window off the screen before it is frozen
            var c = await Ocr.ColorPick.Pick();
            if (c is { } got) Core.ColorBook.Add(got);
            return c;
        }
        finally
        {
            w?.Show();
            if (w is not null) Native.Unattended.Activate(w);
        }
    }

    /// Esc in the picker: the keyboard goes back where it came from.
    public Action? Done
    {
        set => hex.Done = done = value;
    }

    private Action? done;

    public (double h, double s, double v) Hsv => (h, s, v);

    public Color Shown => Ui.Hsv.To(h, s, v);

    /// The pair for the colour shown; while it is still the one it opened on, the pair it opened with (a preset's own,
    /// or a code kept that the rounding there and back would move by a step).
    public Color Light => Shown == first ? firstLight : Accents.Stored(Shown, dark);

    private Color Dark => Shown == first ? firstDark : Accents.DarkOf(Light);

    /// `pair`: the accent in use, for each theme; `at`: the place it was picked at (a gray keeps its hue).
    public AccentPicker((Color dark, Color light) pair, (double h, double s, double v)? at, bool dark, Color[] recent)
    {
        this.dark = dark;
        var shown = dark ? pair.dark : pair.light;
        (h, s, v) = at ?? Ui.Hsv.From(shown);
        first = Shown;
        (firstDark, firstLight) = pair;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        // the pair on top, side by side
        var cells = new Grid();
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        void Fix()
        {
            var light = Accents.MakeVisible(Light);
            Set(this.dark ? Accents.DarkOf(light) : light);
            Picked?.Invoke(Light);
        }
        darkCell = new Pair(true, Tr("다크", "Dark"), Fix);
        lightCell = new Pair(false, Tr("라이트", "Light"), Fix);
        SetColumn(lightCell.Root, 2);
        cells.Children.Add(darkCell.Root);
        cells.Children.Add(lightCell.Root);
        Children.Add(cells);

        var lower = new Grid { Margin = new Thickness(0, 14, 0, 0) };
        lower.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideGap) });
        lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        SetRow(lower, 1);
        Children.Add(lower);

        // the square: white to the hue across, black over it downward
        squareHue = new GradientStop(Colors.Red, 1);
        var across = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        across.GradientStops.Add(new GradientStop(Colors.White, 0));
        across.GradientStops.Add(squareHue);
        var down = new LinearGradientBrush(Color.FromArgb(0, 0, 0, 0), Colors.Black, 90);
        down.Freeze();
        squareThumb = Thumb(squareThumbFill);
        squarePad = Pad(SquareH, 8, across, down, squareThumb);
        square = Focus(squarePad, 8, Tr("채도와 밝기", "Saturation and brightness"), hue: false);
        Wire(squarePad, square, p =>
        {
            s = Math.Clamp(p.X / squareW, 0, 1);
            v = Math.Clamp(1 - p.Y / SquareH, 0, 1);
        });
        square.Tag = (Func<Key, bool>)(key => Nudge(key, (dx, dy) =>
        {
            s = Math.Clamp(s + dx, 0, 1);
            v = Math.Clamp(v + dy, 0, 1);
        }, 0.01, 0.1));

        var hues = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
        foreach (var (c, o) in new[] { (0xFF0000u, 0.0), (0xFFFF00u, 1 / 6.0), (0x00FF00u, 2 / 6.0), (0x00FFFFu, 0.5), (0x0000FFu, 4 / 6.0), (0xFF00FFu, 5 / 6.0), (0xFF0000u, 1.0) })
            hues.GradientStops.Add(new GradientStop(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c), o));
        hues.Freeze();
        stripThumb = Thumb(stripThumbFill);
        stripPad = Pad(StripH, 6, hues, null, stripThumb);
        strip = Focus(stripPad, 6, Tr("색상", "Hue"), hue: true);
        strip.Margin = new Thickness(-3, 9, -3, -3);
        Wire(stripPad, strip, p => h = Math.Clamp(p.X / squareW * 360, 0, 359.9));
        strip.Tag = (Func<Key, bool>)(key => Nudge(key, (dx, dy) => h = Math.Clamp(h + (dx + dy) * 100, 0, 359.9), 0.01, 0.1));

        var left = new StackPanel();
        left.Children.Add(square);
        left.Children.Add(strip);
        lower.Children.Add(left);

        // the side: the code and 화면에서 찍기, the reason a code was not taken, the recent picks
        var side = new StackPanel { MinWidth = 0 };
        SetColumn(side, 2);
        lower.Children.Add(side);
        hex = new ColourField(Code(Shown), placeError: true);
        hex.Applied += code =>
        {
            if (!Accents.TryParse(code, out var c, out _)) return;
            Set(c);
            Picked?.Invoke(Light);
        };
        var drop = ToolUi.TextButton(Tr("화면에서 찍기", "Pick from screen"), async () =>
        {
            if (Eyedrop is null || await Eyedrop() is not { } c) return;
            Set(c);
            Picked?.Invoke(Light);
        });
        drop.Margin = new Thickness(0, 10, 0, 0);
        side.Children.Add(hex);
        hex.HorizontalAlignment = HorizontalAlignment.Left;
        hex.Error.TextWrapping = TextWrapping.Wrap;
        hex.Error.Margin = new Thickness(0, 6, 0, 0);
        side.Children.Add(hex.Error);
        side.Children.Add(drop);
        if (recent.Length > 0)
        {
            var label = Theme.T(Tr("최근 찍은 색", "Recent colors"), 12, Theme.P.TextFaint, Theme.Regular, false);
            label.Margin = new Thickness(0, 16, 0, 7);
            side.Children.Add(label);
            var row = new WrapPanel();
            foreach (var c in recent.Take(8))
            {
                void Pick()
                {
                    Set(c);
                    Picked?.Invoke(Light);
                }
                var chip = new InvokeBorder(Pick)
                {
                    Width = 24,
                    Height = 24,
                    CornerRadius = new CornerRadius(6),
                    Background = new SolidColorBrush(c),
                    BorderBrush = Theme.P.Edge,
                    BorderThickness = new Thickness(1),
                    Margin = new Thickness(0, 0, 2, 2),
                    Cursor = Cursors.Hand,
                    ToolTip = Code(c),
                };
                AutomationProperties.SetName(chip, Code(c));
                chip.TakePointer();
                chip.TakeKeyboard();
                row.Children.Add(chip);
            }
            side.Children.Add(row);
        }

        // a narrow settings window: the square gives way so the side keeps its room
        SizeChanged += (_, e) =>
        {
            double fit = Math.Clamp(e.NewSize.Width - SideGap - SideMinW, SquareMinW, SquareMaxW);
            if (Math.Abs(fit - squareW) < 0.5) return;
            squareW = fit;
            squarePad.Width = stripPad.Width = fit;
            Paint();
        };

        settle.Tick += (_, _) =>
        {
            settle.Stop();
            Picked?.Invoke(Light);
        };
        Paint();
    }

    /// A colour nudged with the keys and not yet kept (its pause has not passed) is kept now. For a host that closes the
    /// picker while another pick may follow at once: the nudge is saved first, so it cannot land after that pick.
    internal void Settle()
    {
        if (!settle.IsEnabled) return;
        settle.Stop();
        Picked?.Invoke(Light);
    }

    /// Which part has the keyboard ("square", "strip", "hex"), to give it back after the settings are drawn again.
    public string? FocusedPart => square.IsKeyboardFocused ? "square" : strip.IsKeyboardFocused ? "strip" : hex.Typing ? "hex" : null;

    public void FocusPart(string? part)
    {
        switch (part)
        {
            case "square":
                Keyboard.Focus(square);
                break;
            case "strip":
                Keyboard.Focus(strip);
                break;
            case "hex":
                hex.FocusBox();
                break;
        }
    }

    /// A colour from outside the square (a code, a pick, the fix): its place, then everything drawn for it.
    private void Set(Color c)
    {
        var (nh, ns, nv) = Ui.Hsv.From(c);
        if (ns > 0.001 && nv > 0.001) h = nh; // a gray keeps the hue it had
        if (nv > 0.001) s = ns;
        v = nv;
        Paint();
        Moved?.Invoke(Light);
    }

    private void Paint()
    {
        var shown = Shown;
        squareHue.Color = Ui.Hsv.To(h, 1, 1);
        stripThumbFill.Color = squareHue.Color;
        squareThumbFill.Color = shown;
        Canvas.SetLeft(squareThumb, s * squareW - 9);
        Canvas.SetTop(squareThumb, (1 - v) * SquareH - 9);
        Canvas.SetLeft(stripThumb, h / 360 * squareW - 9);
        Canvas.SetTop(stripThumb, StripH / 2 - 9);
        hex.Show(Code(shown));
        var (light, darkC) = (Light, Dark);
        double cd = Accents.Contrast(darkC, Accents.DarkGround), cl = Accents.Contrast(light, Accents.LightGround);
        // what 보이게 맞추기 would make of it, for the card that does not stand out to show
        Color? fixedLight = cd < Accents.MinContrast || cl < Accents.MinContrast ? Accents.MakeVisible(light) : null;
        darkCell.Show(darkC, cd, fixedLight is { } fd ? Accents.DarkOf(fd) : null);
        lightCell.Show(light, cl, fixedLight);
        if (UIElementAutomationPeer.FromElement(square) is PlanePeer plane) plane.Changed();
        SliderPeer.Changed(strip);
    }

    /// A change from the pointer or the keys: drawn, and the accent follows.
    private void Changed()
    {
        Paint();
        Moved?.Invoke(Light);
    }

    /// ←→ and ↑↓ move by `step` (Shift: `big`); a key's colour is kept once the keys pause.
    private bool Nudge(Key key, Action<double, double> by, double step, double big)
    {
        double d = (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? big : step;
        switch (key)
        {
            case Key.Left: by(-d, 0); break;
            case Key.Right: by(d, 0); break;
            case Key.Up: by(0, d); break;
            case Key.Down: by(0, -d); break;
            case Key.Escape:
                done?.Invoke();
                return true;
            default: return false;
        }
        Changed();
        settle.Stop();
        settle.Start();
        return true;
    }

    /// Press anywhere on `pad` and drag: the colour follows; letting go keeps it.
    private void Wire(Grid pad, SmoothBorder focus, Action<Point> at)
    {
        pad.MouseLeftButtonDown += (_, e) =>
        {
            Keyboard.Focus(focus);
            pad.CaptureMouse();
            at(e.GetPosition(pad));
            Changed();
            e.Handled = true;
        };
        pad.MouseMove += (_, e) =>
        {
            if (!pad.IsMouseCaptured) return;
            at(e.GetPosition(pad));
            Changed();
        };
        pad.MouseLeftButtonUp += (_, e) =>
        {
            if (!pad.IsMouseCaptured) return;
            pad.ReleaseMouseCapture();
            e.Handled = true;
        };
        pad.LostMouseCapture += (_, _) =>
        {
            settle.Stop();
            Picked?.Invoke(Light);
        };
    }

    /// A gradient pad with its thumb on top (which may hang over its edges).
    private Grid Pad(double height, double radius, Brush fill, Brush? over, FrameworkElement thumb)
    {
        var g = new Grid { Width = squareW, Height = height, Background = Brushes.Transparent };
        g.Children.Add(new SmoothBorder { CornerRadius = new CornerRadius(radius), Background = fill });
        if (over is not null) g.Children.Add(new SmoothBorder { CornerRadius = new CornerRadius(radius), Background = over });
        var canvas = new Canvas { IsHitTestVisible = false };
        canvas.Children.Add(thumb);
        g.Children.Add(canvas);
        return g;
    }

    /// The ring a pad wears while it has the keyboard; the pad answers ←↑↓→ through its Tag (SettingsView.HandleKey).
    private SmoothBorder Focus(Grid pad, double radius, string name, bool hue)
    {
        var b = new PadBorder(this, hue)
        {
            CornerRadius = new CornerRadius(radius + 3),
            BorderThickness = new Thickness(1.5),
            BorderBrush = Brushes.Transparent,
            Padding = new Thickness(1.5),
            Margin = new Thickness(-3),
            Focusable = true,
            FocusVisualStyle = null,
            Cursor = Cursors.Cross,
            Child = pad,
        };
        AutomationProperties.SetName(b, name);
        b.GotKeyboardFocus += (_, _) => b.BorderBrush = Theme.P.Text;
        b.LostKeyboardFocus += (_, _) => b.BorderBrush = Brushes.Transparent;
        return b;
    }

    private sealed class PadBorder(AccentPicker picker, bool hue) : SmoothBorder
    {
        protected override AutomationPeer OnCreateAutomationPeer()
        {
            if (!hue) return new PlanePeer(this, picker);
            int Degrees() => Math.Min(359, (int)Math.Round(picker.h));
            return new SliderPeer(this, 0, 359, Degrees, () => Degrees().ToString(CultureInfo.InvariantCulture) + "°", degrees =>
            {
                picker.h = degrees;
                picker.Changed();
                picker.settle.Stop();
                picker.Picked?.Invoke(picker.Light);
            });
        }
    }

    /// The square has two axes, not one range. Read both in arrow-key order and accept the same code as the field.
    private sealed class PlanePeer(PadBorder owner, AccentPicker picker) : FrameworkElementAutomationPeer(owner), IValueProvider
    {
        private string previous = Words(picker);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Pane;

        protected override string GetClassNameCore() => nameof(AccentPicker);

        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Value ? this : base.GetPattern(pattern);

        public bool IsReadOnly => !Owner.IsEnabled;

        public string Value => Words(picker);

        private static string Words(AccentPicker p) => $"{p.s:P0}, {p.v:P0}, {Code(p.Shown)}";

        public void SetValue(string value)
        {
            if (IsReadOnly) throw new ElementNotEnabledException();
            if (value == Value) return;
            if (!Accents.TryParse(value, out var c, out string error)) throw new ArgumentException(error, nameof(value));
            picker.settle.Stop();
            picker.Set(c);
            picker.Picked?.Invoke(picker.Light);
        }

        public void Changed()
        {
            string now = Value;
            if (now == previous) return;
            string before = previous;
            previous = now;
            RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, now);
        }
    }

    /// A ring in white with a faint dark edge, filled with `fill`.
    private static FrameworkElement Thumb(Brush fill)
    {
        var g = new Grid { Width = 18, Height = 18 };
        g.Children.Add(new Ellipse { Stroke = new SolidColorBrush(Color.FromArgb(0x59, 0, 0, 0)), StrokeThickness = 1 });
        g.Children.Add(new Ellipse { Margin = new Thickness(1), Stroke = Palette.OffWhiteBrush, StrokeThickness = 2, Fill = fill });
        return g;
    }

    private static string Code(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    /// One theme's colour as a slice of Bloom on that theme's own ground: its name and code, a switch that is on, a
    /// chosen row, a primary button in it; under them the contrast and whether it stands out. One that does not:
    /// why, and 보이게 맞추기 with the colour now and the colour it would become.
    private sealed class Pair
    {
        public readonly SmoothBorder Root;
        private readonly bool dark;
        private readonly Palette p = new();
        private readonly SolidColorBrush accent = new(), ink = new(), now = new(), then = new();
        private readonly TextBlock code, contrast, verdict;
        private readonly FrameworkElement why, fix;

        public Pair(bool dark, string name, Action fixIt)
        {
            this.dark = dark;
            p.Apply(dark, null);
            var top = new DockPanel();
            var title = Theme.T(name, 12, p.Text, Theme.Medium);
            code = Theme.T("", 12, p.TextFaint, Theme.Regular);
            code.HorizontalAlignment = HorizontalAlignment.Right;
            DockPanel.SetDock(title, Dock.Left);
            top.Children.Add(title);
            top.Children.Add(code);

            var knob = new Ellipse { Width = 12, Height = 12, Fill = ink, Margin = new Thickness(0, 0, 3, 0), HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            var track = new SmoothBorder { Width = 32, Height = 18, CornerRadius = new CornerRadius(9), Background = accent, VerticalAlignment = VerticalAlignment.Center, Child = knob };
            var rowName = Theme.T(Tr("고른 줄", "Selected row"), 12, p.Text, Theme.Medium, false);
            rowName.VerticalAlignment = VerticalAlignment.Center;
            var chosen = new SmoothBorder { Height = 28, CornerRadius = Radii.Control(28), Background = p.Selected, Padding = new Thickness(12, 0, 12, 0), Margin = new Thickness(10, 0, 10, 0), Child = rowName };
            // Sample the button's ink without repeating the action beside the colour field.
            var sample = new Border { Width = 22, Height = 5, CornerRadius = new CornerRadius(2.5), Background = ink };
            var button = new SmoothBorder { Height = 26, CornerRadius = Radii.Control(26), Background = accent, Padding = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center, Child = sample };
            var slice = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 10, 0, 0) };
            slice.Children.Add(track);
            slice.Children.Add(chosen);
            slice.Children.Add(button);

            // why it does not stand out (only then)
            var whyLine = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 12, 0, 0) };
            var sign = Theme.Glyph(G.Warning, 12, p.Warn);
            sign.VerticalAlignment = VerticalAlignment.Center;
            sign.Margin = new Thickness(0, 1, 6, 0);
            whyLine.Children.Add(sign);
            whyLine.Children.Add(Theme.T(Core.Hangul.KeepAll(Tr("켠 스위치가 배경에 묻힙니다", "Active switches blend into the background")), 12, p.Warn, Theme.Regular));
            why = whyLine;

            // the verdict at the foot: the contrast and whether it stands out, 보이게 맞추기 at the right when it does not
            var foot = new DockPanel { Margin = new Thickness(0, 8, 0, 0), MinHeight = 28, LastChildFill = false };
            fix = FixButton(fixIt);
            DockPanel.SetDock(fix, Dock.Right);
            foot.Children.Add(fix);
            contrast = Theme.T("", 12, p.TextFaint, Theme.Regular, false);
            contrast.VerticalAlignment = VerticalAlignment.Center;
            Typography.SetNumeralAlignment(contrast, FontNumeralAlignment.Tabular);
            foot.Children.Add(contrast);
            verdict = Theme.T("", 12, p.TextFaint, Theme.Regular, false);
            verdict.VerticalAlignment = VerticalAlignment.Center;
            verdict.Margin = new Thickness(8, 0, 0, 0);
            foot.Children.Add(verdict);

            var stack = new DockPanel { LastChildFill = false };
            foreach (var part in new FrameworkElement[] { top, slice, why })
            {
                DockPanel.SetDock(part, Dock.Top);
                stack.Children.Add(part);
            }
            DockPanel.SetDock(foot, Dock.Bottom);
            stack.Children.Add(foot);
            Root = new SmoothBorder
            {
                CornerRadius = Radii.Menu,
                Background = p.Solid,
                BorderBrush = p.Edge,
                BorderThickness = new Thickness(1),
                Padding = new Thickness(14, 12, 14, 12),
                Child = stack,
            };
        }

        /// 보이게 맞추기 in this theme's look, with the colour now and the colour it would become before its words.
        private SmoothBorder FixButton(Action fixIt)
        {
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Chip(now));
            var arrow = Theme.T("→", 10, p.TextFaint, Theme.Regular, false);
            arrow.VerticalAlignment = VerticalAlignment.Center;
            arrow.Margin = new Thickness(3, 0, 3, 0);
            line.Children.Add(arrow);
            line.Children.Add(Chip(then));
            var words = Theme.Label(Tr("보이게 맞추기", "Adjust for visibility"), 12, p.Text, Theme.Medium, inBorder: true);
            words.Margin = new Thickness(8, 0, 0, 0);
            line.Children.Add(words);
            var b = ButtonLook.Apply(new InvokeBorder(fixIt) { Height = 28, CornerRadius = Radii.Control(28), Padding = new Thickness(8, 0, 10, 0), Cursor = Cursors.Hand, Child = line, VerticalAlignment = VerticalAlignment.Center }, p);
            AutomationProperties.SetName(b, words.Text);
            b.TakePointer();
            b.TakeKeyboard();
            return b;
        }

        private SmoothBorder Chip(Brush fill) => new() { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Background = fill, BorderBrush = p.Edge, BorderThickness = new Thickness(1), VerticalAlignment = VerticalAlignment.Center };

        /// `c` on this ground with its contrast `ratio`; `fixedTo`: the colour 보이게 맞추기 would give it, when the pair
        /// does not stand out.
        public void Show(Color c, double ratio, Color? fixedTo)
        {
            accent.Color = c;
            ink.Color = Palette.InkOn(c, dark);
            code.Text = Code(c);
            bool low = ratio < Accents.MinContrast;
            string r = ratio.ToString("0.0", CultureInfo.InvariantCulture);
            contrast.Text = Tr($"대비 {r}", $"Contrast {r}");
            verdict.Text = low ? Tr("잘 안 보임", "Low contrast") : Tr("잘 보임", "Clearly visible");
            contrast.Foreground = verdict.Foreground = low ? p.Warn : p.TextFaint;
            why.Visibility = low ? Visibility.Visible : Visibility.Collapsed;
            fix.Visibility = low && fixedTo is not null ? Visibility.Visible : Visibility.Collapsed;
            now.Color = c;
            then.Color = fixedTo ?? c;
        }
    }
}
