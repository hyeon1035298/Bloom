namespace Bloom.Board.Charts;

/// One value of an area series (below 0 drawn as 0), with the band it fills from `Lower` to `Upper` and its top edge at `Y`.
internal sealed record AreaPoint(int Index, string Label, double Value, string ValueText, double Lower, double Upper, double X, double Y);
