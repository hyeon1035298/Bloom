using System.Windows.Media;

namespace Bloom.Ui;

/// One stop of the gradient the glass's rim is drawn with: how far along it sits (0 to 1; GlassLook.RimFrom, RimTo) and its
/// colour. Composition (GlassSheet) and WPF (SheetPaint) draw the same stops.
internal readonly record struct GlassStop(float At, Color Color);
