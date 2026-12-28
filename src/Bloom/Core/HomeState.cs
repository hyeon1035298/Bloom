using System.Collections.Generic;
using System.Linq;

namespace Bloom.Core;

/// How a home is put together: its blocks with all that is kept of each, how many columns they stand in (Home.Picked) and
/// where those part. A copy: what is changed on the home later leaves it as it is.
internal sealed class HomeState
{
    private readonly double split;
    private readonly double[]? split3;

    public HomeState(IEnumerable<HomeWidget> blocks, int columns, double split, double[]? split3, int room = 0, int wide = HomeGrid.Tracks)
    {
        Blocks = [.. blocks.Select(w => w.Copy())];
        if (room == 0) Home.Stack(Blocks);
        (Room, Wide) = (room, wide);
        Columns = columns;
        this.split = split;
        this.split3 = split3?.ToArray();
    }

    /// The home of now.
    public static HomeState Now() => HomeBook.Current?.Copy() ?? First();

    public HomeState Copy() => new(Blocks, Columns, split, split3, Room, Wide);

    public static HomeState First() => First(Settings.Current);

    internal static HomeState First(Settings s) =>
        new(Home.Ordered(s.Home), s.HomeColumnCount, s.HomeSplit, s.HomeSplit3, s.HomeRoom, s.HomeWide);

    /// Its blocks, to be read only once it is made.
    public List<HomeWidget> Blocks { get; }

    public int Columns { get; set; }
    public int Room { get; set; }
    public int Wide { get; set; }

    /// Where `count` columns part (Home.Cuts).
    public double[]? Cuts(int count) => count == 2 ? [split] : split3;

    /// The home as it was then, kept.
    public void PutBack() => HomeBook.Put(HomeBook.At, Copy());

    internal void PutFirst()
    {
        var s = Settings.Current;
        s.Home = [.. Blocks.Select(w => w.Copy())];
        (s.HomeColumnCount, s.HomeSplit, s.HomeSplit3) = (Columns, split, split3?.ToArray());
        (s.HomeRoom, s.HomeWide) = (Room, Wide);
        Settings.Save();
    }

    public bool Same(HomeState other) => Room == other.Room && Wide == other.Wide && Columns == other.Columns && split.Equals(other.split)
        && Json.Serialize(split3) == Json.Serialize(other.split3) && Json.Serialize(Blocks) == Json.Serialize(other.Blocks);
}
