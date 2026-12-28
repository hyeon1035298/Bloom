namespace Bloom.Core;

/// Where a block goes: to one side of what stands at `Path` of the tree, or on a block in the same place.
internal readonly record struct HomeTarget(HomeSide Side, int[] Path)
{
    /// Over or under it, and not beside it.
    public bool Upright => Side is HomeSide.Above or HomeSide.Below;
}
