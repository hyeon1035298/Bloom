namespace Bloom.Core;

/// A block's place on the home as it is kept: its first track, the tracks it is wide and the modules it is high
/// (HomeGrid). Where it stands from above follows from the order of the blocks: under those before it that lie over a track
/// of its own (HomeCut.Tops). `Own`: its height was set by hand and stays until set again or the page is straightened.
internal readonly record struct HomePlace(string Key, int X, int W, int H, bool Own = false)
{
    /// Past its last track.
    public int End => X + W;
}
