using System.Collections.Generic;

namespace Bloom.Core;

/// 쓰던 홈: the home a finished one of 홈 편집's drawer took the place of, kept in the settings (Settings.PreviousHome) so
/// that it can be brought back once the editing has ended too. There is one, the last one left.
internal sealed record PreviousHome
{
    public List<HomeWidget>? Blocks { get; init; }
    public int Room { get; init; }
    public int Wide { get; init; } = HomeGrid.Tracks;
    public int Columns { get; init; }
    public double Split { get; init; } = 0.5;
    public double[]? Split3 { get; init; }

    /// The launcher's kept width (Settings.Width) with this home, and with the one in its place. It goes back with the home
    /// as long as it is still the latter: one dragged by hand since stays.
    public int Width { get; init; }
    public int WidthAfter { get; init; }

    /// How the finished home in its place stood as it was picked (FinishedHome.Arranged). Null: another of the user's own
    /// homes is in its place.
    public string? After { get; init; }

    /// The launcher was `was` wide and is `width` now, by a home or a number of columns picked and not by hand.
    public PreviousHome Widened(int was, int width) => WidthAfter == was ? this with { WidthAfter = width } : this;

    public static PreviousHome Of(HomeState home, int width, int widthAfter) => new()
    {
        Blocks = home.Blocks.ConvertAll(w => w.Copy()),
        Columns = home.Columns,
        Room = home.Room,
        Wide = home.Wide,
        Split = home.Cuts(2)![0],
        Split3 = home.Cuts(3),
        Width = width,
        WidthAfter = widthAfter,
    };

    /// The home as it was, its blocks read from the settings as the user's own are.
    public HomeState State() => new(Home.Ordered(Blocks), Columns, Split, Split3, Room, Wide);
}
