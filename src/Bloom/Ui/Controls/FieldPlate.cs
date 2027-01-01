using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The plate of a field of one line: a card's ground with its line round it, in the corner of a row. The line is what shows
/// where to type, as the ground alone does not stand out in the dark theme. What a conversation is typed into is rounder
/// (Radii.Field), and a value on a settings row has the look of the lists beside it (TextField).
internal static class FieldPlate
{
    public const double Height = 32;

    /// `box`: what is typed into on it, for the line to follow (null: it is always being typed into).
    public static T Of<T>(T field, Control? box = null) where T : SmoothBorder
    {
        field.Background = Theme.P.Card;
        field.BorderBrush = Line(false);
        field.BorderThickness = new Thickness(1);
        field.Role = () => Radii.Row;
        if (box is not null) box.IsKeyboardFocusedChanged += (_, _) => field.BorderBrush = Line(box.IsKeyboardFocused);
        return field;
    }

    public static Brush Line(bool typedInto) => typedInto ? Theme.P.EdgeStrong : Theme.P.CardLine;
}
