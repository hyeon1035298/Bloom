using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Bloom.Ui;

/// Track.Thumb isn't a dependency property: each track made by the scroll template supplies its own.
internal sealed class ThinTrack : Track
{
    /// The thumb's whole hit area; the stroke grows inward over the content without resizing the track.
    public const double Reach = 12;
    private const double Rest = 4, Held = 8;

    private static readonly ControlTemplate Grip = MakeGrip();

    public ThinTrack() => Thumb = new Thumb { Template = Grip };

    private static ControlTemplate MakeGrip()
    {
        var hit = new FrameworkElementFactory(typeof(Grid));
        hit.SetValue(Panel.BackgroundProperty, Brushes.Transparent);
        var border = new FrameworkElementFactory(typeof(Border), "Grip");
        border.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Right);
        border.SetValue(WidthProperty, Rest);
        border.SetValue(Border.CornerRadiusProperty, Radii.Bar(Held));
        border.SetResourceReference(Border.BackgroundProperty, "AL.Thumb");
        hit.AppendChild(border);
        var template = new ControlTemplate(typeof(Thumb)) { VisualTree = hit };
        foreach (var property in new[] { IsMouseOverProperty, Thumb.IsDraggingProperty })
            template.Triggers.Add(new Trigger { Property = property, Value = true, Setters = { new Setter(WidthProperty, Held, "Grip") } });
        return template;
    }
}
