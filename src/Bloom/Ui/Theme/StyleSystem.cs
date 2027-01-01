namespace Bloom.Ui;

/// What a style leaves free in the system window, in dip (SystemLines): from its edges to a region and from one region to the
/// next; and how high a row is that says something under its name. `Apart`: from one row that stands for itself to the next,
/// each on a plane of its own; null: those lie together on one.
internal sealed record StyleSystem(double Edge, double Gap, double Row, double? Apart = null);
