using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using Bloom.App;
using Bloom.Music;

namespace Bloom.Ui;

/// One upright line of the PC (PcFader) on the home: its name, its number, the line it is set on, and for a sound the key
/// that turns it off, where there is room for one, lit while it is off. A press on the name of a sound does the same.
internal sealed class PcLevel : Panel
{
    /// The room a press on the name has round its letters.
    private const double NameSides = 6, NameEnds = 3;

    private const double GlyphSize = 12;

    /// A struck microphone (Segoe Fluent's MicOff).
    private const char MicrophoneOff = '\uF781';

    /// The room before the unit, and its size.
    private const double UnitGap = 3, UnitSize = TextSize.Aside;

    private readonly PcState pc;
    private readonly TextBlock name = Theme.T("", LevelPlaces.NameSize, Theme.P.TextDim), figure;
    private readonly FrameworkElement title;
    private readonly UprightSlider line = new(home: true);
    private readonly TextBlock sign = Theme.Glyph(' ', GlyphSize, Theme.P.TextDim);
    private Run? muted;
    private readonly InvokeBorder[] keys;
    private readonly StackPanel digit = new() { Orientation = Orientation.Horizontal, Margin = new Thickness(-Row.CapLead, 0, 0, 0) };
    private readonly Func<Size, LevelPlaces> places;
    private PcFader shown;

    /// `places`: where its pieces stand in the room it is given.
    public PcLevel(PcFader fader, PcState pc, Func<Size, LevelPlaces> places)
    {
        (this.pc, this.places, shown) = (pc, places, fader);
        figure = Figure.Of("", LevelPlaces.NameSize, Theme.P.Text, fader.Knob.Kind == KnobKind.Screen ? "%" : null, UnitSize, UnitGap);
        title = fader.Mutes ? MuteButton(new InvokeBorder(Mute) { Child = name, CornerRadius = Radii.Key, Padding = new Thickness(NameSides, NameEnds, NameSides, NameEnds), Margin = new Thickness(-NameSides, -NameEnds, -NameSides, -NameEnds) }, plane: true) : name;
        keys = fader.Mutes ? [MuteButton(ButtonLook.Toggle(new InvokeBorder(Mute) { Child = sign, CornerRadius = Radii.Control(LevelPlaces.KeyHigh) }, () => Silent), plane: false)] : [];
        line.Moved += to => this.pc.Set(shown.Knob, to);
        foreach (var piece in (UIElement[])[title, figure, line, .. keys, digit]) Children.Add(piece);
        Draw();
    }

    /// Its digit stands over its name.
    public (Panel Place, UIElement Over) Digit => (digit, title);

    /// Shows the same line as it stands now.
    public void Show(PcFader fader)
    {
        if (fader == shown) return;
        bool wasSilent = Silent;
        shown = fader;
        if (wasSilent != Silent) InvalidateMeasure();
        Draw();
    }

    private static InvokeBorder MuteButton(InvokeBorder button, bool plane)
    {
        button.TakePointer(plane);
        return button;
    }

    private void Mute()
    {
        if (shown.Percent is not null) pc.Mute(shown.Knob, !shown.Muted);
    }

    private void Draw()
    {
        var p = Theme.P;
        int? level = shown.Percent is { } percent ? (int)Math.Round(percent) : null;
        bool silent = Silent;
        name.Text = shown.Short;
        Figure.Set(figure, level is { } at ? VolumeLevel.Words(at) : VolumeLevel.None);
        figure.Foreground = level is null || silent ? p.TextFaint : p.Text;
        (line.Value, line.Faint) = (level, silent);
        AutomationProperties.SetName(line, shown.Name);
        ToolTip = shown.Help ?? (shown.Knob.Kind is KnobKind.App or KnobKind.Screen ? shown.Name : null); // its short name may be cut
        if (title is not InvokeBorder pressed) return;
        string does = Does(silent);
        (sign.Text, sign.Foreground) = ((shown.Knob.Kind == KnobKind.Microphone ? MicrophoneOff : PlayerGlyph.Mute).ToString(), silent ? p.Desk.PickedInk : p.TextDim);
        foreach (var button in (InvokeBorder[])[pressed, .. keys])
        {
            (button.IsEnabled, button.ToolTip) = (level is not null, does);
            AutomationProperties.SetName(button, $"{shown.Name}, {does}");
        }
        foreach (var key in keys) key.Restyle();
    }

    private bool Silent => shown is { Muted: true, Percent: not null };

    private string Does(bool silent) => shown.Knob.Kind == KnobKind.Microphone
        ? silent ? Tr("마이크 켜기", "Unmute mic") : Tr("마이크 끄기", "Mute mic")
        : silent ? Tr("소리 켜기", "Unmute") : Tr("소리 끄기", "Mute");

    protected override Size MeasureOverride(Size availableSize)
    {
        var at = places(availableSize);
        // Without the key, carry its sign on the same line as the saved volume.
        if (at.Keys is null && Silent && muted is null)
        {
            muted = new Run("\u2009" + sign.Text) { FontFamily = sign.FontFamily, FontSize = GlyphSize };
            figure.Inlines.Add(muted);
        }
        else if ((at.Keys is not null || !Silent) && muted is not null)
        {
            figure.Inlines.Remove(muted);
            muted = null;
        }
        at.Measure(title, figure, line, keys);
        OnLine.Fit(digit, double.PositiveInfinity);
        return availableSize;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var at = places(finalSize);
        at.Arrange(title, figure, line, keys);
        at.Name(digit);
        return finalSize;
    }
}
