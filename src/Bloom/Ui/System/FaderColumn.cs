using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.Ui;

/// One of the PC's upright lines (PcFader): its number over the line it is set on, and under that its glyph or the icon of
/// the program, which turns the sound off and on where it has one, over its name. The line takes the height there is. On the
/// home it is used with the pointer alone, as the keyboard stays with the search line.
internal sealed class FaderColumn : Panel
{
    private const double NumberHigh = 22, LineGap = 9, MarkHigh = 24, NameGap = 5, NameHigh = 16;
    private const double NumberSize = 18, GlyphSize = 17, IconSize = 24, MutedSize = 14, NameSize = 12;

    /// How wide what turns the sound off is to press, and how far it goes past its glyph's line above and below.
    private const double MarkWide = 30, MarkPast = 2;

    /// How wide the place is that takes a press on the line.
    private const double LineWide = 60;

    /// What stands over the line, and under it: without its name and with it. And all of it but the line, the same.
    public const double Over = NumberHigh + LineGap, UnderUnnamed = LineGap + MarkHigh, Under = UnderUnnamed + NameGap + NameHigh;
    public const double Unnamed = Over + UnderUnnamed, Around = Over + Under;

    /// The room over the number's figures and under the name's letters in the lines they stand on.
    public const double FreeOver = 5, FreeUnder = 4;

    private readonly PcState pc;
    private readonly TextBlock number, muted, name;
    private readonly UprightSlider line = new();
    private readonly SmoothBorder mark;
    private PcFader shown;
    private bool named = true;

    public FaderColumn(PcFader fader, PcState pc)
    {
        (this.pc, shown) = (pc, fader);
        number = Figure.Of("", NumberSize, Theme.P.Text);
        (number.HorizontalAlignment, number.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
        muted = Theme.Glyph(PlayerGlyph.Mute, MutedSize, Theme.P.TextFaint);
        name = Theme.T("", NameSize, Theme.P.TextFaint);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        mark = fader.Mutes ? MuteButton() : new SmoothBorder();
        line.Moved += to => this.pc.Set(shown.Knob, to);
        foreach (var piece in (UIElement[])[number, muted, line, mark, name]) Children.Add(piece);
        Draw(null);
    }

    public Knob Knob => shown.Knob;

    /// Whether its name is under it.
    public bool Named
    {
        get => named;
        set
        {
            if (value == named) return;
            named = value;
            name.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
            InvalidateMeasure();
        }
    }

    /// Tab stops at the line, which ↑ ↓ move, and at what turns the sound off.
    public void TakeKeyboard()
    {
        line.TakeKeyboard();
        (mark as InvokeBorder)?.TakeKeyboard();
    }

    /// Shows the same line as it stands now.
    public void Show(PcFader fader)
    {
        if (fader == shown) return;
        var was = shown;
        shown = fader;
        Draw(was);
    }

    /// Makes `columns`, which are in `on`, those of `faders`. One whose line is there still stays the same element: it may be
    /// held while others come and go. `keyboard`: Tab stops at them. True where there are more or fewer than before.
    public static bool Match(UIElementCollection on, List<FaderColumn> columns, IReadOnlyList<PcFader> faders, PcState pc, bool keyboard = false)
    {
        int had = columns.Count;
        var old = columns.ToDictionary(c => c.Knob);
        columns.Clear();
        foreach (var fader in faders)
        {
            if (old.Remove(fader.Knob, out var column)) column.Show(fader);
            else
            {
                on.Add(column = new FaderColumn(fader, pc));
                if (keyboard) column.TakeKeyboard();
            }
            columns.Add(column);
        }
        foreach (var gone in old.Values) on.Remove(gone);
        return columns.Count != had;
    }

    private InvokeBorder MuteButton()
    {
        var button = new InvokeBorder(() =>
        {
            if (shown.Percent is not null) pc.Mute(shown.Knob, !shown.Muted);
        })
        { CornerRadius = Radii.Control(MarkHigh + 2 * MarkPast) };
        button.TakePointer(plane: true);
        return button;
    }

    /// `was`: what it showed until now; null: nothing.
    private void Draw(PcFader? was)
    {
        var p = Theme.P;
        int? level = shown.Percent is { } percent ? (int)Math.Round(percent) : null;
        bool silent = shown.Muted && level is not null;
        Figure.Set(number, level is { } at ? VolumeLevel.Words(at) : VolumeLevel.None);
        number.Foreground = level is null ? p.TextFaint : p.Text;
        number.Visibility = silent ? Visibility.Hidden : Visibility.Visible;
        muted.Visibility = silent ? Visibility.Visible : Visibility.Hidden;
        (line.Value, line.Faint) = (level, silent);
        AutomationProperties.SetName(line, shown.Name);
        if (was?.Glyph != shown.Glyph || was.Exe != shown.Exe) mark.Child = Picture();
        if (shown.Exe is not null) mark.Child.Opacity = silent ? ButtonLook.Unusable : 1;
        if (mark is InvokeBorder button)
        {
            string does = Does(silent);
            (button.IsEnabled, button.ToolTip) = (level is not null, does);
            AutomationProperties.SetName(button, $"{shown.Name}, {does}");
        }
        name.Text = shown.Short;
        ToolTip = shown.Help ?? (shown.Knob.Kind is KnobKind.App or KnobKind.Screen ? shown.Name : null); // its short name may be cut
    }

    private FrameworkElement Picture() => shown.Exe is { } program ? Icons.Build(IconSpec.Shell(program), IconSize) : Theme.Glyph(shown.Glyph, GlyphSize, Theme.P.TextDim);

    private string Does(bool silent) => shown.Knob.Kind == KnobKind.Microphone
        ? silent ? Tr("마이크 켜기", "Unmute mic") : Tr("마이크 끄기", "Mute mic")
        : silent ? Tr("소리 켜기", "Unmute") : Tr("소리 끄기", "Mute");

    private double Taken => named ? Around : Unnamed;

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : LineWide, height = double.IsFinite(availableSize.Height) ? availableSize.Height : Taken;
        foreach (UIElement piece in InternalChildren) piece.Measure(new Size(width, height));
        return new Size(width, height);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double wide = finalSize.Width, across = Math.Min(wide, LineWide), high = Math.Max(0, finalSize.Height - Taken);
        double top = NumberHigh + LineGap, foot = top + high + LineGap;
        number.Arrange(new Rect(0, 0, wide, NumberHigh));
        muted.Arrange(new Rect(0, 0, wide, NumberHigh));
        line.Arrange(new Rect((wide - across) / 2, top, across, high));
        mark.Arrange(new Rect((wide - MarkWide) / 2, foot - MarkPast, MarkWide, MarkHigh + 2 * MarkPast));
        name.Arrange(new Rect(0, foot + MarkHigh + NameGap, wide, NameHigh));
        return finalSize;
    }
}
