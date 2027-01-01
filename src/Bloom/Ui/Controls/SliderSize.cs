namespace Bloom.Ui;

/// A slider's measures, in dip: its handle across the line and along it (its ends round), how thick the line is, and the
/// room beside the handle that parts it from the line. `Shade`: the handle floats, with a soft shade under it. The usual one
/// is the style's (StyleForm.Slider).
internal sealed record SliderSize(double Across, double Along, double Bar, double Gap, bool Shade = false);
