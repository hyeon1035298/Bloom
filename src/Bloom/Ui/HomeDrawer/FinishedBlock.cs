namespace Bloom.Ui;

/// One block of a finished home: its key, the column it starts in, how many columns wide it is, how high (null: as high as
/// it is by itself), and for a token block the period it shows (Ai\TokenPeriod's name; null: the one it has).
internal sealed record FinishedBlock(string Key, int Column, int Span = 1, double? Height = null, string? Period = null);
