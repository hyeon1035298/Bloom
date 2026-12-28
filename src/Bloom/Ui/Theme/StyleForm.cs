namespace Bloom.Ui;

/// What a style gives a screen besides its colours (Palette): the corners, the titles and large figures, how a window's bands
/// part from its content, a switch, a slider's handle, the room in the system window, and its glass in the dark and the light
/// theme. One table per style (StyleForm.Default.cs, StyleForm.Glass.cs): a screen takes what it draws by what it is and never
/// asks which style is shown.
internal sealed partial record StyleForm(StyleCorners Corners, StyleWords Words, StyleBands Bands, StyleSwitch Switch, SliderSize Slider, StyleSystem System, GlassLook Dark, GlassLook Light)
{
    /// The form of the style in use.
    public static StyleForm Now => Of(UiStyle.Key);

    /// The form of a style (UiStyle's keys), for a picture of it whichever one is in use.
    public static StyleForm Of(string style) => style == UiStyle.GlassKey ? Glass : Default;

    public static StyleForm[] All => [Default, Glass];
}
