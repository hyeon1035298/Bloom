using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The home's AI accounts in the look picked (UsageLook): one alone under its own name (UsageAlone), up to six beside each
/// other in a wide block or where that is the layout (UsagePillar with a gauge for each limit, UsageRail with one, else
/// UsageCell and UsageSmall), else one under another (UsageLines), those of a long list in two columns where the block is
/// wide. Another shape moves nothing: all of them have the same heights.
internal static class UsageBlock
{
    /// From how wide words on the accounts stand beside each other, how wide each has to be then, and how many of them do.
    private const double BesideLeast = 420, CellLeast = 116;
    private const int BesideMost = 6;

    /// The same for small ones, which a place too low for a line each has, and between two of them. Two accounts have their
    /// lines in the lowest place there is.
    private const double SmallLeast = 46, SmallBetween = 14, SmallEdgeBetween = 6;
    private const int SmallFrom = 3;

    /// So many accounts are listed in one column at the most where there is room for two, which there is from so wide words on.
    private const int ColumnMost = 4;
    private const double ColumnsFrom = 580;

    /// Between two accounts beside each other, the line in the middle of it, how much less than them it is high at each end,
    /// and between two cards with an edge of their own.
    private const double Between = 32, Line = 1, LineShort = 8, EdgeBetween = 12;

    /// The modules a place is high for the accounts beside each other or one alone.
    private const int Low = 2, Usual = 3, High = 4;

    /// The narrowest plate for an account beside others, or alone, and for a list of them; and how much a new width of the
    /// block is held against.
    private const double OneWide = 136, ListWide = 220;
    private const int Stiff = 2, BandStiff = 20;

    /// The lines of an account in the highest list, and in the usual one, which is lower where they are more than `Few`.
    private const double LinesMost = 2.3, LinesUsual = 2, LinesOfMany = 1.6;
    private const int Few = 3;

    private static bool Beside(int accounts, double words) => accounts is > 1 and <= BesideMost && words >= BesideLeast && Each(accounts, words, Between) >= CellLeast;

    private static bool Small(int accounts, double words) => accounts >= SmallFrom && Narrow(accounts, words);

    private static bool Narrow(int accounts, double words) => accounts is > 1 and <= BesideMost && Each(accounts, words, SmallBetween) >= SmallLeast;

    private static double Each(int accounts, double words, double between) => (words - between * (accounts - 1)) / accounts;

    /// A line for each account is one under another, however wide the block is.
    private static int Columns(UsageLayout layout, int accounts, double words) => layout != UsageLayout.Lines && accounts > ColumnMost && words >= ColumnsFrom ? 2 : 1;

    private static int Lines(int accounts, int columns) => (accounts + columns - 1) / columns;

    /// Whether the accounts stand beside each other on `rows`: as picked, where they have the room for that, else as the
    /// place has it. One too low for a line each has them so in any layout.
    private static bool Abreast(UsageLayout layout, int accounts, double words, int rows) =>
        layout == UsageLayout.Beside && Narrow(accounts, words) || layout != UsageLayout.Lines && Beside(accounts, words)
        || rows < Lines(accounts, Columns(layout, accounts, words));

    /// Block `s` with `accounts` on it. `openAccounts`: where one that is signed out is signed in again. `hand`: what the user
    /// takes hold of them with; null: they are only looked at.
    public static void Fill(Section s, IReadOnlyList<UsageSays> accounts, UsageLook look, Action openAccounts, UsageHand? hand = null)
    {
        if (!accounts.Any(a => a.Pages.Any(p => p.Limits.Count > 1))) look = look with { Every = false }; // each has its one already
        // State the common period once. A different limit (also after a page turn) identifies itself on its card.
        string? counted = accounts.Select(a => a.Page?.Counted).OfType<string>().GroupBy(c => c).MaxBy(g => g.Count())?.Key;
        if (accounts.Count == 1) (s.Head, counted) = (HomeHead.None, null); // it is headed by its own name
        else if (counted is not null) (s.Choice, s.ChoiceKey) = (() => Theme.T(counted, Row.HomeRest, Theme.P.TextFaint), counted);
        s.Size = words => SizeOf(accounts, words, look);
        s.Lay = at =>
        {
            string? common = at.Head == HomeHead.None ? null : counted;
            UsageFace[] faces = [.. accounts.Select(a => new UsageFace(a, look, common, openAccounts, hand))];
            return Lay(faces, at, look);
        };
    }

    private static HomeSpec SizeOf(IReadOnlyList<UsageSays> all, double words, UsageLook look)
    {
        int accounts = all.Count;
        if (accounts == 0) return HomeSpec.Of([EmptyBlock.Rows]);
        if (accounts == 1) return HomeSpec.Between(Low, High, Usual, OneWide, Stiff);
        if (Abreast(look.Layout, accounts, words, HomeSpec.Most))
        {
            // A full band can keep its details together in two rows, if a gauge for each limit has the room there. Give
            // spare rows to lists before stretching it; all three hand sizes remain available, independent of the
            // gauge setting.
            double wide = Rails(all, words, look.Every).Wide;
            var (least, most) = look.Every ? UsagePillar.High(all, wide) : default;
            bool band = accounts >= SmallFrom && wide >= UsageRail.Full && least <= Low * HomeGrid.Module;
            int usual = Math.Max(band ? Low : Usual, (int)Math.Ceiling(least / HomeGrid.Module)), high = Math.Max(High, (int)Math.Ceiling(most / HomeGrid.Module));
            return HomeSpec.Between(Low, high, usual, ListWide, band ? BandStiff : Stiff)
                with
            { CompactBand = band };
        }
        int lines = Lines(accounts, Columns(look.Layout, accounts, words));
        return HomeSpec.Between(look.Layout != UsageLayout.Lines && Small(accounts, words) ? Math.Min(Low, lines) : lines,
            (int)Math.Ceiling(LinesMost * lines), (int)Math.Ceiling((lines > Few ? LinesOfMany : LinesUsual) * lines), ListWide, Stiff);
    }

    private static HomeBody Lay(IReadOnlyList<UsageFace> accounts, HomeSpot at, UsageLook look)
    {
        if (accounts.Count == 0) return EmptyBlock.In(Nothing(), at);
        if (accounts.Count == 1) return Alone(accounts[0], at);
        var on = new Placed(at.Inner, at.Body);
        bool gauge = look.Shape == UsageShape.Gauge, every = gauge && look.Every, named = false;
        if (UiStyle.Liquid && gauge && !every && look.Layout != UsageLayout.Beside && at.Inner >= 285 &&
            accounts.Count <= 4 && at.Body >= 84 * accounts.Count)
        {
            // A tall block can give every account its own baseline and a full-width meter.
            double row = at.Body / accounts.Count;
            for (int i = 0; i < accounts.Count; i++)
            {
                var f = accounts[i];
                on.Put(new UsageCard(f, () => UsageRail.Draw(f, at.Inner, row, full: true)), 0, row * i, at.Inner, row);
            }
        }
        else if (!Abreast(look.Layout, accounts.Count, at.Inner, at.Rows)) named = InLines(on, accounts, at, look.Layout, every);
        else if (gauge) named = InRails(on, accounts, at, every);
        else if (Beside(accounts.Count, at.Inner)) InCells(on, accounts, at);
        else InSmallCells(on, accounts, at);
        return named ? HomeBody.Of(on) with { Choice = () => Theme.T(UsageFace.Tells, Row.HomeRest, Theme.P.TextFaint) } : HomeBody.Of(on);
    }

    /// How wide each of `accounts` is with a gauge beside the others, and between two of them: less where they are narrow, if a
    /// gauge for each limit (`every`) has no room else.
    private static (double Wide, double Between) Rails(IReadOnlyList<UsageSays> accounts, double words, bool every)
    {
        double wide = Each(accounts.Count, words, UsageRail.Between);
        return Beside(accounts.Count, words) || every && wide >= UsagePillar.Least(accounts) ? (wide, UsageRail.Between) : (Each(accounts.Count, words, SmallBetween), SmallBetween);
    }

    /// Beside each other. True: each limit has its name (UsageFace.Tells).
    private static bool InRails(Placed on, IReadOnlyList<UsageFace> accounts, HomeSpot at, bool every)
    {
        var (wide, between) = Rails([.. accounts.Select(f => f.Says)], at.Inner, every);
        var plan = every ? UsagePillar.For(accounts, wide, at.Body) : null;
        double line = Math.Min(at.Body, plan?.Bottom ?? High * HomeGrid.Module) - LineShort;
        for (int i = 0; i < accounts.Count; i++)
        {
            var f = accounts[i];
            double x = i * (wide + between);
            on.Put(new UsageCard(f, () => plan is null ? UsageRail.Draw(f, wide, at.Body) : UsagePillar.Draw(f, wide, at.Body, plan)), x, 0, wide, at.Body);
            if (i > 0) on.Put(new Border { Background = Theme.P.Rule, SnapsToDevicePixels = true }, x - (between + Line) / 2, LineShort / 2, Line, line);
        }
        return plan is not null;
    }

    private static HomeBody Alone(UsageFace f, HomeSpot at)
    {
        var on = new Placed(at.Inner, at.Body);
        // the gauge is the plate's edge, under all the words: another page is another share there too
        var edge = f.Shape == UsageShape.Edge ? new Decorator() : null;
        on.Put(new UsageCard(f, () =>
        {
            if (edge is not null) edge.Child = UsageAlone.Edge(f);
            return UsageAlone.Draw(f, at.Inner, at.Body, at.Rows);
        }), 0, 0, at.Inner, at.Body);
        return HomeBody.Of(on) with { Under = edge };
    }

    private static void InCells(Placed on, IReadOnlyList<UsageFace> accounts, HomeSpot at)
    {
        bool edged = accounts[0].Shape == UsageShape.Edge;
        double between = edged ? EdgeBetween : Between, wide = Each(accounts.Count, at.Inner, between);
        double line = Math.Min(at.Body, High * HomeGrid.Module) - 2 * LineShort; // in a higher place it ends with what it parts
        for (int i = 0; i < accounts.Count; i++)
        {
            var f = accounts[i];
            double x = i * (wide + between);
            on.Put(new UsageCard(f, () => UsageCell.Draw(f, wide, at.Body, at.Rows)), x, 0, wide, at.Body);
            if (i > 0 && !edged) on.Put(new Border { Background = Theme.P.Rule, SnapsToDevicePixels = true }, x - (between + Line) / 2, LineShort, Line, line);
        }
    }

    private static void InSmallCells(Placed on, IReadOnlyList<UsageFace> accounts, HomeSpot at)
    {
        double between = accounts[0].Shape == UsageShape.Edge ? SmallEdgeBetween : SmallBetween, wide = Each(accounts.Count, at.Inner, between);
        bool named = accounts.All(f => f.NameWide <= UsageSmall.Beside(f.Shape, wide));
        for (int i = 0; i < accounts.Count; i++)
        {
            var f = accounts[i];
            on.Put(new UsageCard(f, () => UsageSmall.Draw(f, wide, at.Body, named)), i * (wide + between), 0, wide, at.Body);
        }
    }

    /// One under another. True: each limit has its name (UsageFace.Tells).
    private static bool InLines(Placed on, IReadOnlyList<UsageFace> accounts, HomeSpot at, UsageLayout layout, bool every)
    {
        int columns = Columns(layout, accounts.Count, at.Inner), lines = Lines(accounts.Count, columns);
        double high = at.Body / lines, second = at.Middle + HomeSpot.FromMiddle, first = columns == 1 ? at.Inner : at.Middle - HomeSpot.FromMiddle;
        double least = Math.Min(first, columns == 1 ? first : at.Inner - second);
        bool under = false;
        var said = UsageMeters.Reset.None;
        double tab = every ? UsageLines.Tab(accounts, least, high, out under, out said) : UsageLines.Tab(accounts.Max(f => f.NameWide), least);
        for (int i = 0; i < accounts.Count; i++)
        {
            var f = accounts[i];
            double wide = i < lines ? first : at.Inner - second;
            on.Put(new UsageCard(f, () => every ? UsageLines.Every(f, wide, high, tab, under, said) : UsageLines.Draw(f, wide, high, tab)),
                i < lines ? 0 : second, Math.Round(i % lines * high), wide, high); // on whole pixels every line looks like the next
        }
        return every;
    }

    /// Why there are no accounts.
    private static string Nothing() => AiUsage.Busy ? Tr("AI 사용량을 불러오는 중입니다", "Loading AI usage")
        : Tr("사용량을 불러오지 못했습니다. Claude Code, Codex, Antigravity CLI에 로그인되어 있는지 확인하세요", "Could not fetch usage. Check that you are signed in to Claude Code, Codex, or Antigravity CLI");
}
