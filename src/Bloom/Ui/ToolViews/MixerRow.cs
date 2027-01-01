using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using Bloom.App;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.Ui;

/// One of the PC's volumes (PcFader) as a row of the mixer: its glyph or the program's icon, which turns the sound off and
/// on, its name, the rail it is set on and its number. The view says where each stands (MixerLines), the same for every row.
internal sealed class MixerRow : Panel
{
    private const double GlyphSize = 16, IconSize = 20, Words = 13, NumberSize = TextSize.Aside;

    /// How large what turns the sound off is to press.
    private const double MarkSize = 30;

    private readonly PcState pc;
    private readonly TextBlock name, number;
    private readonly LevelRail rail;
    private readonly SmoothBorder mark;
    private PcFader shown;
    private MixerLines lines;

    public MixerRow(PcFader fader, PcState pc)
    {
        (this.pc, shown) = (pc, fader);
        bool all = fader.Knob == Knob.Output;
        name = Theme.Label("", Words, Theme.P.Text, all ? Theme.Medium : Theme.Regular, ellipsis: true);
        number = Theme.Label("", NumberSize, Theme.P.TextFaint);
        number.TextAlignment = TextAlignment.Right;
        Typography.SetNumeralAlignment(number, FontNumeralAlignment.Tabular);
        rail = new LevelRail(accent: all);
        rail.Moved += to => this.pc.Set(shown.Knob, to);
        rail.TakeKeyboard();
        mark = fader.Mutes ? MuteButton() : new SmoothBorder();
        foreach (var piece in (UIElement[])[mark, name, rail, number]) Children.Add(piece);
        Draw(null);
    }

    public Knob Knob => shown.Knob;

    /// Where its parts stand.
    public MixerLines Lines
    {
        set
        {
            if (value == lines) return;
            lines = value;
            InvalidateMeasure();
        }
    }

    /// Shows the same volume as it stands now.
    public void Show(PcFader fader)
    {
        if (fader == shown) return;
        var was = shown;
        shown = fader;
        Draw(was);
    }

    /// Makes `rows`, which are in `on`, those of `faders`. One whose volume is there still stays the same element: it may be
    /// held while others come and go. True where there are more or fewer than before.
    public static bool Match(UIElementCollection on, List<MixerRow> rows, IReadOnlyList<PcFader> faders, PcState pc)
    {
        int had = rows.Count;
        var old = rows.ToDictionary(row => row.Knob);
        rows.Clear();
        foreach (var fader in faders)
        {
            if (old.Remove(fader.Knob, out var row)) row.Show(fader);
            else on.Add(row = new MixerRow(fader, pc));
            rows.Add(row);
        }
        foreach (var gone in old.Values) on.Remove(gone);
        return rows.Count != had;
    }

    private InvokeBorder MuteButton()
    {
        var button = new InvokeBorder(() =>
        {
            if (shown.Percent is not null) pc.Mute(shown.Knob, !shown.Muted);
        })
        { Role = () => Radii.Control(MarkSize) };
        button.TakePointer(plane: true);
        button.TakeKeyboard();
        return button;
    }

    /// `was`: what it showed until now; null: nothing.
    private void Draw(PcFader? was)
    {
        int? level = shown.Percent is { } percent ? (int)Math.Round(percent) : null;
        bool silent = Silent(shown);
        number.Text = level is { } at && !silent ? VolumeLevel.Words(at) : VolumeLevel.None;
        (rail.Value, rail.Faint) = (level, silent);
        AutomationProperties.SetName(rail, shown.Name);
        if (was is null || was.Glyph != shown.Glyph || was.Exe != shown.Exe || Silent(was) != silent) mark.Child = Picture(silent);
        if (mark is InvokeBorder button)
        {
            string does = Does(silent);
            (button.IsEnabled, button.ToolTip) = (level is not null, does);
            AutomationProperties.SetName(button, $"{shown.Name}, {does}");
        }
        name.Text = shown.Short;
        name.Foreground = level is null || silent ? Theme.P.TextDim : Theme.P.Text;
        ToolTip = shown.Help ?? (shown.Knob.Kind is KnobKind.App or KnobKind.Screen ? shown.Name : null); // its name may be cut
    }

    private static bool Silent(PcFader fader) => fader is { Muted: true, Percent: not null };

    /// A struck speaker in the place of its picture while its sound is off.
    private FrameworkElement Picture(bool silent)
    {
        if (!silent && shown.Exe is { } program)
        {
            var icon = Icons.Build(IconSpec.Shell(program), IconSize);
            icon.HorizontalAlignment = HorizontalAlignment.Center;
            return icon;
        }
        return Theme.Glyph(silent ? PlayerGlyph.Mute : shown.Glyph, GlyphSize, Theme.P.TextDim);
    }

    private string Does(bool silent) => shown.Knob.Kind == KnobKind.Microphone
        ? silent ? Tr("마이크 켜기", "Unmute mic") : Tr("마이크 끄기", "Mute mic")
        : silent ? Tr("소리 켜기", "Unmute") : Tr("소리 끄기", "Mute");

    protected override Size MeasureOverride(Size availableSize)
    {
        double wide = double.IsFinite(availableSize.Width) ? availableSize.Width : lines.End, high = double.IsFinite(availableSize.Height) ? availableSize.Height : MarkSize;
        mark.Measure(new Size(MarkSize, MarkSize));
        name.Measure(new Size(lines.NameWide, high));
        rail.Measure(new Size(lines.RailWide, high));
        number.Measure(new Size(MixerLines.NumberWide, high));
        return new Size(wide, high);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double high = finalSize.Height, size = Math.Min(MarkSize, high);
        mark.Arrange(new Rect(lines.Middle - MarkSize / 2, (high - size) / 2, MarkSize, size));
        name.Arrange(new Rect(lines.Name, 0, lines.NameWide, high));
        rail.Arrange(new Rect(lines.Rail, 0, lines.RailWide, high));
        number.Arrange(new Rect(lines.End - MixerLines.NumberWide, 0, MixerLines.NumberWide, high));
        return finalSize;
    }
}
