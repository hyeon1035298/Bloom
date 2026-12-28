using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;

namespace Bloom.Ui;

/// The volume as a card of it changes it, in place: by its slider, and by steps (← →, 작게 and 크게). It is the Tag of the
/// card's row, where the keys find it. `set` has the volume set, `show` puts a new one on the card, `settled` comes
/// once after a step or when the slider is let go.
internal sealed class VolumeLevel
{
    /// How far a step goes.
    public const int Step = 10;

    /// In the number's place where there is none.
    public const string None = "–";

    private readonly ILevelSlider slider;
    private readonly int drawn; // the level the card was made for
    private readonly Action<int> set;
    private readonly Action<string> show;
    private readonly Action? settled;

    public VolumeLevel(ILevelSlider slider, Action<int> set, Action<string> show, Action? settled = null)
    {
        (this.slider, drawn, this.set, this.show, this.settled) = (slider, slider.Level, set, show, settled);
        AutomationProperties.SetName((DependencyObject)slider, Tr("볼륨", "Volume"));
        slider.Moved += To;
        slider.Settled += () => settled?.Invoke();
    }

    public static string Words(int level) => level.ToString(CultureInfo.InvariantCulture);

    /// `steps` of Step up or down.
    public void By(int steps)
    {
        To(Math.Clamp(slider.Level + steps * Step, 0, 100));
        settled?.Invoke();
    }

    /// The card as it was drawn: its home block is kept only where the volume is that one again (Launcher.KeepHome).
    public void Restore() => Show(drawn);

    private void To(int level)
    {
        set(level);
        Show(level);
    }

    private void Show(int level)
    {
        slider.Level = level;
        show(Words(level));
    }
}
