using System.Windows.Media;

namespace Bloom.Ui.Board;

/// The area of one mark of a chart that shows `Text` as a tooltip while the pointer is over it.
internal sealed record LiveCardChartHit(Geometry Area, string Text);
