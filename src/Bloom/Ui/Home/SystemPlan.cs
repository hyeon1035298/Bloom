using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Core;

namespace Bloom.Ui;

/// How 시스템 lies in the room its words have: what has a level on upright lines at the right, and what is pressed beside
/// them, as rows in a narrow and high place and as tiles else. All levels are there; what is pressed goes from the end where
/// there is no room for it.
internal sealed class SystemPlan
{
    /// From this width on there are tiles at every height.
    private const double TilesFrom = 580;

    /// Under this height the lines are low ones, and there are tiles at every width.
    private const double Low = 4 * HomeGrid.Module;

    /// Between what is pressed and the lines, and from the lines to the rule between them, where that is rows.
    private const double Apart = 20, RuleApart = 10;

    /// The room between two tiles, how wide one is about, and one without a seat at the least.
    private const double Gap = 8, TileWide = 150, LeastWide = 104;

    /// From this height on there are three lines of tiles.
    private const double ThreeFrom = 180;

    /// The highest a row gets, and the room the words of one need beside the lines.
    private const double RowMost = 72, RowLeast = 124;

    /// The rows it needs under its head at the least: with lines beside tiles, and with lines beside rows.
    private const int LeastTiles = 2, LeastRows = 4;

    private readonly IReadOnlyList<int> lines;
    private readonly double wide, high, start, room, step;
    private readonly int across = 1, down = 1; // the tiles to a line, and their lines

    /// `lines`: how many upright lines each level has (a brightness has one for each monitor). `items`: how many things are
    /// pressed. `column`: how wide a low line is.
    public SystemPlan(double wide, double high, IReadOnlyList<int> lines, int items, double column = LevelPlaces.LowColumn)
    {
        (this.wide, this.high, this.lines) = (wide, high, lines);
        int count = lines.Sum();
        bool low = high < Low && LowFits(wide, count, items, column);
        Level = low ? LevelForm.Low : LevelForm.Column;
        room = Beside(wide, count, low ? LevelPlaces.AcrossLow(count, column) : LevelPlaces.Across(count));
        double gap = low ? LevelPlaces.LowGap : LevelPlaces.ColumnGap;
        step = items > 0 ? (low ? column : LevelPlaces.Column) + gap : count == 0 ? 0 : (wide + gap) / count; // alone they share the width
        Tiles = wide >= TilesFrom || high < Low;
        if (!Tiles)
        {
            Shown = Math.Min(items, (int)Math.Round(high / HomeGrid.Module));
            return;
        }
        // planes, which go as far past the words as those of the rows and buttons of other blocks
        start = -DayRows.Out;
        room += (count == 0 ? 2 : 1) * DayRows.Out;
        down = Math.Clamp(items, 1, high >= ThreeFrom ? 3 : 2);
        across = Math.Clamp((int)Math.Round(room / TileWide), 1, Fit(High(down) < PcTileView.TileHigh ? LeastWide : PcTileView.SnugWide));
        if (across == 1 && items > down) across = Math.Min(2, Fit(LeastWide)); // rather two narrow ones than half of them left out
        across = Math.Min(across, (items + down - 1) / down);
        Shown = Math.Min(items, across * down);
    }

    /// How many tiles at least `tile` wide stand in a line.
    private int Fit(double tile) => Math.Max(1, (int)((room + Gap) / (tile + Gap)));

    /// The heights it has a design for where its words are `wide` across.
    public static HomeSpec Size(double wide, IReadOnlyList<int> lines, int items, double column = LevelPlaces.LowColumn)
    {
        const double least = RowLeast + 2 * HomeSpot.Side;
        const int most = 8;
        int count = lines.Sum();
        double needs = Math.Max(least, 2 * HomeSpot.Side + (items > 0 ? RowLeast + Apart : 0) + LevelPlaces.Across(count));
        int from = LowFits(wide, count, items, column) ? LeastTiles : LeastRows;
        if (wide >= TilesFrom)
        {
            const int usually = 4, mostTiles = 6;
            int all = usually; // as high as all that is pressed needs
            while (all < mostTiles && new SystemPlan(wide, all * HomeGrid.Module, lines, items, column).Shown < items) all++;
            return HomeSpec.Between(from, mostTiles, all, needs).UpTo(8);
        }
        int usual = items < 3 ? from : Math.Clamp((int)Math.Ceiling(1.2 * items), LeastRows, 6); // a row of two lines of words for each
        int top = items == 0 ? most : Math.Clamp(2 * items, usual, most); // lines alone may be as long as they like
        return HomeSpec.Between(from, top, usual, needs).UpTo(8);
    }

    /// Whether `count` low lines have their room, and what is pressed its own beside them.
    private static bool LowFits(double wide, int count, int items, double column)
    {
        double lines = LevelPlaces.AcrossLow(count, column);
        return items == 0 ? lines <= wide : Beside(wide, count, lines) >= LeastWide;
    }

    /// What `count` lines that are `across` together leave of the width.
    private static double Beside(double wide, int count, double across) => count == 0 ? wide : Math.Max(0, wide - across - Apart);

    /// How many of what is pressed it has room for.
    public int Shown { get; }

    public LevelForm Level { get; }

    /// What is pressed is tiles, else rows.
    public bool Tiles { get; }

    /// Where the rule before the lines stands, which rows have; null: there is none.
    public double? Rule => Tiles || lines.Count == 0 || Shown == 0 ? null : room + Apart - RuleApart;

    /// How each of what is pressed is laid out: all tiles alike, whatever the last one is wide.
    public PcTileForm Form => Tiles ? PcTileView.AsTile(new Size(One, High(down))) : PcTileView.InLine(Item(0).Height);

    private double High(int many) => (high - Gap * (many - 1)) / many;

    /// How wide a tile is.
    private double One => Math.Max(0, (room + Gap) / across - Gap);

    /// The place of the lines of level `i`.
    public Rect Line(int i)
    {
        double gap = Level == LevelForm.Low ? LevelPlaces.LowGap : LevelPlaces.ColumnGap;
        int before = lines.Take(i).Sum();
        return new Rect(wide + gap - (lines.Sum() - before) * step, Below, Math.Max(0, lines[i] * step - gap), high - Below);
    }

    /// How far down the lines begin beside rows, so that their names stand on one line with that of the first row, as long as
    /// they keep their keys.
    private double Below
    {
        get
        {
            if (Tiles || Shown == 0) return 0;
            double below = PcTileView.NameIn(Item(0).Height) - LevelPlaces.NameIn;
            return high - below < LevelPlaces.KeysInBlock ? 0 : below;
        }
    }

    /// The place of what is pressed as `i`: of a tile its plane, which is as wide as the rest of the line where it is the
    /// last one; of a row its words.
    public Rect Item(int i)
    {
        if (!Tiles)
        {
            double each = Math.Min(RowMost, high / Shown);
            return new Rect(0, i * each, room, each);
        }
        var (line, at) = Math.DivRem(i, across);
        double x = at * (One + Gap), tall = High(down);
        return new Rect(start + x, line * (tall + Gap), i == Shown - 1 ? Math.Max(0, room - x) : One, tall);
    }
}
