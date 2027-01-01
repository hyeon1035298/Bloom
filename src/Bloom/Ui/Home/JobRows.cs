using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The jobs of the home's AI 작업 block in the place it got. While one waits for the user it leads the block (JobLead): the
/// upper part of the plate is its own, in a tone that goes from edge to edge, and the others stand under the seam. Where none
/// waits they are rows of two lines, or of one line each in the lowest place. Two stand in a line where the block is wide
/// enough, and part where the page's own lines do.
internal sealed class JobRows : Panel
{
    /// The least a block's words take for two jobs beside each other.
    // Two 248-DIP cells with their shared gutter. This also fits two tracks of a
    // three-track home when the navigation is visible.
    private const double WideLeast = 2 * 248 + 2 * HomeSpot.FromMiddle;

    /// The rows the lead has at the least, and those of a line of jobs under it.
    public const int LeadLeast = 2;
    private const int StripRows = 2;

    /// From the lead's rows to the seam. Under it a job has `StripRows`, of which its plane has `StripHigh`, `StripAbove` in.
    private const double ToSeam = 24, StripAbove = 6, StripHigh = 48;

    /// A row of two lines: its least, its most. In a place of `LowRows` more than one job are lines of one row each.
    private const double RowLeast = 48, RowMost = 72;
    private const int LowRows = 2;

    /// From a job's seat to its words and the size of its title, under the lead and in a list.
    private const double StripGap = 14, StripTitle = 14, ListGap = 13, ListTitle = TextSize.Row;

    private static readonly Size Button = new(64, 30);

    private readonly List<Rect> places = [];
    private readonly Size room;

    private JobRows(HomeSpot at) => room = new Size(at.Wide - 2 * HomeSpot.RowSide, at.Body);

    /// Where the rows stand, in their order.
    public IReadOnlyList<Rect> Places => places;

    /// The heights the block has a design for with `jobs`, those that wait first, where its words are `words` wide.
    public static HomeSpec SpecOf(IReadOnlyList<JobItem> jobs, double words)
    {
        const int most = 10, usual = 6, usualWide = 4, stiff = 3;
        const double wide = 208; // plate insets, the answer button and its gap, then 68 dip for the title
        int often = words >= WideLeast ? usualWide : usual, across = words >= WideLeast ? 2 : 1;
        if (jobs is not [{ Waits: true }, ..]) return HomeSpec.Between(LowRows, Math.Min(most, 2 * jobs.Count), Math.Min(often, (3 * jobs.Count + 1) / 2), wide, stiff).Fills();
        int all = LeadLeast + StripRows * Lines(jobs.Count - 1, across);
        return HomeSpec.Between(LeadLeast, Math.Min(most, all + LeadLeast), Math.Min(often, all), wide, stiff).Fills();
    }

    /// `jobs` in the place `at`, as many as it has room for, each of its items with the look it has there.
    public static HomeBody Lay(IReadOnlyList<JobItem> jobs, HomeSpot at)
    {
        var rows = new JobRows(at);
        return jobs is [{ Waits: true }, ..] ? rows.Led(jobs, at) : rows.Even(jobs, at);
    }

    /// The first job in the lead, the others in lines under it. A last one alone in its line has all of it.
    private HomeBody Led(IReadOnlyList<JobItem> jobs, HomeSpot at)
    {
        int across = at.Inner >= WideLeast ? 2 : 1, lines = Math.Clamp((at.Rows - LeadLeast) / StripRows, 0, Lines(jobs.Count - 1, across));
        int lead = at.Rows - lines * StripRows, shown = Math.Min(jobs.Count, 1 + lines * across);
        double high = lead * HomeGrid.Module, seam = high + ToSeam;
        var under = Tone(at, lines > 0 ? at.Top + seam : null, out var chosen);
        jobs[0].Item.Data = (Func<ResultItem, Row>)(_ => JobLead.Of(jobs[0], at.Inner, lead, chosen));
        places.Add(new Rect(0, lines > 0 ? StripAbove : 0, room.Width, high));
        for (int i = 1; i < shown; i++)
        {
            var job = jobs[i];
            job.Item.Data = (Func<ResultItem, Row>)(_ => RowOf(job, StripHigh, StripGap, StripTitle));
            int line = (i - 1) / across, column = (i - 1) % across;
            Place(at, seam + line * StripRows * HomeGrid.Module + StripAbove, StripHigh, column, column == 0 && i == shown - 1 ? 1 : across);
        }
        return HomeBody.Of(shown, this) with { Under = under };
    }

    private HomeBody Even(IReadOnlyList<JobItem> jobs, HomeSpot at)
    {
        bool low = at.Rows <= LowRows && jobs.Count > 1;
        int fit = low ? at.Rows : Math.Max(1, (int)(at.Body / RowLeast)), across = at.Inner >= WideLeast && jobs.Count > fit ? 2 : 1;
        int shown = Math.Min(jobs.Count, fit * across);
        double high = low ? HomeGrid.Module : Math.Min(RowMost, at.Body / Lines(shown, across));
        for (int i = 0; i < shown; i++) Place(at, i / across * high, high, i % across, across);
        double from = low ? Row.LinedFrom([.. jobs.Take(shown).Select(j => j.Item)], places.Min(p => p.Width) - 2 * LauncherSpace.RowPad) : 0;
        foreach (var job in jobs.Take(shown))
            job.Item.Data = low ? (Func<ResultItem, Row>)(i => Row.Lined(i, from)) : _ => RowOf(job, high, ListGap, ListTitle);
        return HomeBody.Of(shown, this);
    }

    /// One more row: in column `column` of `across`, `y` under the block's first one.
    private void Place(HomeSpot at, double y, double high, int column, int across)
    {
        double from = column == 0 ? 0 : at.Middle + HomeSpot.FromMiddle, to = across == 1 || column > 0 ? at.Inner : at.Middle - HomeSpot.FromMiddle;
        places.Add(new Rect(from, y, Math.Max(0, to - from) + 2 * LauncherSpace.RowPad, high)); // a plane goes past its words
    }

    /// A job under the lead or in a list. One that waits too says so and has a button of its own, a lesser one.
    public static Row RowOf(JobItem job, double high = RowMost, double gap = ListGap, double title = ListTitle)
    {
        if (!job.Waits) return Row.Job(job.Item, high, gap, title);
        Row row = null!;
        var button = job.Item.Run is null ? null : ActionButton.Step(JobLead.AnswerWords, Button, false, () => row.Clicked?.Invoke());
        return row = Row.Job(job.Item, high, gap, title, JobLead.Under(job), button);
    }

    /// The lead's tone on the plate, down to its `seam` with the line there, or over all of it. `chosen` lies on it, clear
    /// until the lead is chosen or under the pointer: a plane of its own would be a third one on the plate.
    private static Placed Tone(HomeSpot at, double? seam, out SmoothBorder chosen)
    {
        double high = HomeGrid.High(at.Modules);
        var on = new Placed(at.Wide, high);
        SmoothBorder Plane(Brush fill) => on.Put(new SmoothBorder { Background = fill, Role = seam is null ? () => Radii.Card : () => Radii.Top(Radii.Card) }, 0, 0, at.Wide, seam ?? high);
        Plane(Theme.P.Lead);
        chosen = Plane(Brushes.Transparent);
        if (seam is { } line) on.Put(new Border { Background = Theme.P.LeadLine }, 0, line, at.Wide, 1);
        return on;
    }

    private static int Lines(int count, int across) => (count + across - 1) / across;

    /// Whether the rows `one` and `other` of this panel stand beside each other.
    public bool Beside(Row one, Row other) =>
        Children.IndexOf(one) is >= 0 and var a && Children.IndexOf(other) is >= 0 and var b && places[a].Y == places[b].Y;

    protected override Size MeasureOverride(Size available)
    {
        for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Measure(places[i].Size);
        return room;
    }

    protected override Size ArrangeOverride(Size final)
    {
        for (int i = 0; i < InternalChildren.Count; i++) InternalChildren[i].Arrange(places[i]);
        return final;
    }
}
