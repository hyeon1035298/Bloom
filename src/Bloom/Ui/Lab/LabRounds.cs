namespace Bloom.Ui;

/// How often a job may repeat its main step (a redrawing, a correction, a fix).
internal static class LabRounds
{
    public const int Min = 1, Max = 5, Default = 1;
}
