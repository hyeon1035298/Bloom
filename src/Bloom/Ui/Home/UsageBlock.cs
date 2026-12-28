using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Ai;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The home's AI accounts in the shape picked (UsageShape): one alone under its own name (UsageAlone), up to four beside each
/// other in a wide block (UsageCell), else one under another (UsageLines), those of a long list in two columns where the block
/// is wide. Another shape moves nothing: all four have the same heights.
internal static class UsageBlock
{
    /// From how wide words on the accounts stand beside each other, how wide each has to be then, and how many of them do.
    private const double BesideLeast = 580, CellLeast = 120;
    private const int BesideMost = 6;

    /// The same for small ones, which a place too low for a line each has, and between two of them. Two accounts have their
    /// lines in the lowest place there is.
    private const double SmallLeast = 46, SmallBetween = 14, SmallEdgeBetween = 6;
    private const int SmallFrom = 3;

    /// So many accounts are listed in one column at the most where there is room for two.
    private const int ColumnMost = 4;

    /// Between two accounts beside each other, the line in the middle of it, how much less than them it is high at each end,
    /// and between two cards with an edge of their own.
    private const double Between = 32, Line = 1, LineShort = 8, EdgeBetween = 12;

    /// The modules a place is high for the accounts beside each other or one alone.
    private const int Low = 2, Usual = 3, High = 4;

    /// The narrowest plate for an account beside others, or alone, and for a list of them; and how much a new width of the
    /// block is held against.
    private const double OneWide = 150, ListWide = 260;
    private const int Stiff = 2;

    /// The lines of an account in the highest list, and in the usual one, which is lower where they are more than `Few`.
    private const double LinesMost = 2.3, LinesUsual = 2, LinesOfMany = 1.6;
    private const int Few = 3;

    private static bool Beside(int accounts, double words) => accounts is > 1 and <= BesideMost && words >= BesideLeast && Each(accounts, words, Between) >= CellLeast;

    private static bool Small(int accounts, double words) => accounts is >= SmallFrom and <= BesideMost && Each(accounts, words, SmallBetween) >= SmallLeast;

    private static double Each(int accounts, double words, double between) => (words - between * (accounts - 1)) / accounts;

    private static int Columns(int accounts, double words) => accounts > ColumnMost && words >= BesideLeast ? 2 : 1;

    private static int Lines(int accounts, int columns) => (accounts + columns - 1) / columns;

    /// Block `s` with `accounts` on it. `openAccounts`: where one that is signed out is signed in again.
    public static void Fill(Section s, IReadOnlyList<UsageSays> accounts, UsageShape shape, Action openAccounts)
    {
        // the head says what the figures count: what most of them do
        string? counted = accounts.Select(a => a.Page?.Counted).OfType<string>().GroupBy(c => c).MaxBy(g => g.Count())?.Key;
        if (accounts.Count == 1) (s.Head, counted) = (HomeHead.None, null); // it is headed by its own name
        else if (counted is not null) (s.Choice, s.ChoiceKey) = (() => Theme.T(counted, Row.HomeRest, Theme.P.TextFaint), counted);
        s.Size = words => SizeOf(accounts.Count, words);
        s.Lay = at => Lay([.. accounts.Select(a => new UsageFace(a, shape, counted, openAccounts))], at);
    }

    private static HomeSpec SizeOf(int accounts, double words)
    {
        if (accounts == 0) return HomeSpec.Of([EmptyBlock.Rows]);
        if (accounts == 1) return HomeSpec.Between(Low, High, Usual, OneWide, Stiff);
        if (Beside(accounts, words)) return HomeSpec.Between(Low, High, Usual, OneWide * accounts, Stiff);
        int lines = Lines(accounts, Columns(accounts, words));
        return HomeSpec.Between(Small(accounts, words) ? Math.Min(Low, lines) : lines, (int)Math.Ceiling(LinesMost * lines), (int)Math.Ceiling((lines > Few ? LinesOfMany : LinesUsual) * lines), ListWide, Stiff);
    }

    private static HomeBody Lay(IReadOnlyList<UsageFace> accounts, HomeSpot at)
    {
        if (accounts.Count == 0) return EmptyBlock.In(Nothing(), at);
        if (accounts.Count == 1) return Alone(accounts[0], at);
        var on = new Placed(at.Inner, at.Body);
        if (Beside(accounts.Count, at.Inner)) InCells(on, accounts, at);
        else if (at.Rows < Lines(accounts.Count, Columns(accounts.Count, at.Inner))) InSmallCells(on, accounts, at);
        else InLines(on, accounts, at);
        return HomeBody.Of(on);
    }

    private static HomeBody Alone(UsageFace f, HomeSpot at)
    {
        if (f.Shape != UsageShape.Edge) return HomeBody.Of(new UsageCard(f.Says, () => UsageAlone.Draw(f, at.Inner, at.Body, at.Rows)));
        // the gauge is the plate's edge, under all the words: another page is another share there too
        var edge = new Decorator();
        return HomeBody.Of(new UsageCard(f.Says, () =>
        {
            edge.Child = UsageAlone.Edge(f);
            return UsageAlone.Draw(f, at.Inner, at.Body, at.Rows);
        })) with
        { Under = edge };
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
            on.Put(new UsageCard(f.Says, () => UsageCell.Draw(f, wide, at.Body, at.Rows)), x, 0, wide, at.Body);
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
            on.Put(new UsageCard(f.Says, () => UsageSmall.Draw(f, wide, at.Body, named)), i * (wide + between), 0, wide, at.Body);
        }
    }

    private static void InLines(Placed on, IReadOnlyList<UsageFace> accounts, HomeSpot at)
    {
        int columns = Columns(accounts.Count, at.Inner), lines = Lines(accounts.Count, columns);
        double high = at.Body / lines, second = at.Middle + HomeSpot.FromMiddle, first = columns == 1 ? at.Inner : at.Middle - HomeSpot.FromMiddle;
        double tab = UsageLines.Tab(accounts.Max(f => f.NameWide), Math.Min(first, columns == 1 ? first : at.Inner - second));
        for (int i = 0; i < accounts.Count; i++)
        {
            var f = accounts[i];
            double wide = i < lines ? first : at.Inner - second;
            on.Put(new UsageCard(f.Says, () => UsageLines.Draw(f, wide, high, tab)), i < lines ? 0 : second, i % lines * high, wide, high);
        }
    }

    /// Why there are no accounts.
    private static string Nothing() => AiUsage.Busy ? Tr("AI 사용량을 불러오는 중입니다", "Loading AI usage")
        : Tr("사용량을 불러오지 못했습니다. Claude Code, Codex, Antigravity CLI에 로그인되어 있는지 확인하세요", "Could not fetch usage. Check that you are signed in to Claude Code, Codex, or Antigravity CLI");
}
