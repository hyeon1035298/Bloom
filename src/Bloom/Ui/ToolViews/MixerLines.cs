using System;

namespace Bloom.Ui;

/// The upright lines a mixer's rows keep to: the middle of their pictures, where the names and the rails begin, and where
/// the numbers end. They go by the width alone, so that a rail that is held never moves as programs come and go.
internal readonly record struct MixerLines(double Middle, double Name, double Rail, double End)
{
    /// Room for three figures.
    public const double NumberWide = 30;

    /// From this width on the rows are the launcher's, tall ones from the next; narrower ones are the system window's, whose
    /// pictures and names stand under those of its other rows.
    private const double LauncherFrom = 340, TallFrom = 440;
    private const double Low = 42, Tall = 56;

    /// Between a name and its rail, and between the rail and the number.
    private const double NameGap = 12, NumberGap = 8;

    public double NameWide => Math.Max(0, Rail - NameGap - Name);
    public double RailWide => Math.Max(0, End - NumberWide - NumberGap - Rail);

    public static double Row(double width) => width >= TallFrom ? Tall : Low;

    public static MixerLines On(double width)
    {
        bool launcher = width >= LauncherFrom;
        double middle = launcher ? 16 : PcMixerView.Column / 2;
        double name = launcher ? 36 : middle + SystemLines.Picture / 2 + SystemLines.PictureGap;
        double names = launcher ? Math.Clamp(width * 0.2, 72, 160) : Math.Clamp(width * 0.28, 40, 88);
        return new MixerLines(middle, name, Math.Round(name + names + NameGap), Math.Max(name, width - 8));
    }
}
