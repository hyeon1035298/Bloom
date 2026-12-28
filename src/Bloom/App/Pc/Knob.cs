namespace Bloom.App;

internal enum KnobKind
{
    Output,
    Microphone,
    /// A program in the mixer.
    App,
    /// A monitor's brightness.
    Screen,
}

/// A value of the PC that a slider sets, from 0 to 100 (PcState.Set).
internal readonly record struct Knob(KnobKind Kind, string Id = "")
{
    public static Knob Output => new(KnobKind.Output);
    public static Knob Microphone => new(KnobKind.Microphone);

    public static Knob Of(MixerApp app) => new(KnobKind.App, app.Key);

    public static Knob Of(PcScreen screen) => new(KnobKind.Screen, screen.Id);

    /// Whether setting it to `percent` turns on a sound that is muted, as more than nothing is to be heard. The microphone
    /// stays as it is: nobody would notice that it hears them.
    public bool Unmutes(double percent) => percent > 0 && Kind is KnobKind.Output or KnobKind.App;
}
