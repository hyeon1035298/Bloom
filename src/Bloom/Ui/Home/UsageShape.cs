namespace Bloom.Ui;

/// How the AI accounts on the home show what their figures tell: on the gauge every other level has (GaugeShapes), in large
/// numbers, or along the edge of a pill. Picked by itself (UsageShapes), so a change of style leaves it as it is.
internal enum UsageShape
{
    Gauge,
    Number,
    Edge,
}
