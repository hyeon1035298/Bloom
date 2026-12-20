namespace Bloom.Ai;

/// Only a delta for a known assistant item can be applied directly. Everything else invalidates the current read.
internal sealed record T3Update(string ItemId, int Offset, string Chunk)
{
    // Refresh includes an idle conversation's model and completed turns. Activity is for live views only.
    public static readonly T3Update Refresh = new("", -1, "");
    public static readonly T3Update Activity = new("", -2, "");
}
