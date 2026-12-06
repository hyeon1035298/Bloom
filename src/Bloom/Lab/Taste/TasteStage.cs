namespace Bloom.Lab;

/// The steps of a run, in order: measure the source, the AI writes the canvas, the gate checks it, the AI fixes what it found.
internal enum TasteStage
{
    Measure,
    Write,
    Check,
    Fix,
}
