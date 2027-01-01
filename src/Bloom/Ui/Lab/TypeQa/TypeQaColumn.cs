using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Type QA's left column: the letters by line, each with its part of the picture and what is to be put right on it, and
/// under them the checks, those to look at first, the passed ones and those that did not apply behind 통과.
internal sealed class TypeQaColumn
{
    private const double Dot = 8, DotRoom = 19;

    /// Room round a letter in its small picture, as a share of its size.
    private const double CropRoom = 0.08;

    private readonly StudioColumn column = new();
    private readonly Dictionary<int, StudioRow> letters = new();
    private readonly Dictionary<string, StudioRow> checks = new();
    private readonly List<UIElement> passed = new();
    private readonly MotionTrack turn = new();
    private TextBlock? chevron;
    private bool open;

    /// A letter's row was pressed (its index).
    public event Action<int>? LetterPicked;

    /// A check's row was pressed (CheckKey, SkippedKey).
    public event Action<string>? CheckPicked;

    public FrameworkElement View => column;

    public static string CheckKey(int finding) => "f" + finding;

    public static string SkippedKey(int skipped) => "s" + skipped;

    /// `small`: the picture about as large as the rows need it; null while it is read.
    public void Show(TypeQaReport? report, TypeQaPieces? cut, TypeQaPlan? plan, BitmapSource? small, int? letter, string? check)
    {
        column.Clear();
        letters.Clear();
        checks.Clear();
        passed.Clear();
        turn.Stop();
        chevron = null;
        if (cut is { Pieces.Count: > 0 } && plan is not null)
        {
            column.Group(Tr("글자", "Letters"));
            foreach (var line in cut.Pieces.GroupBy(p => p.Line).OrderBy(g => g.Key))
            {
                column.Sub(Tr($"{line.Key}줄", $"Line {line.Key}"));
                foreach (var p in line.OrderBy(p => p.Index)) column.Add(Letter(p, cut, plan, small));
            }
        }
        if (report is not null) Checks(report);
        Choose(letter, check);
    }

    public void Choose(int? letter, string? check)
    {
        foreach (var (index, row) in letters) row.On = index == letter;
        foreach (var (key, row) in checks) row.On = key == check;
        if (open || check is null || !checks.TryGetValue(check, out var chosen) || !passed.Contains(chosen)) return;
        open = true; // chosen by its picture on the canvas: its row is seen
        Unfold();
    }

    private StudioRow Letter(TypeQaPiece p, TypeQaPieces cut, TypeQaPlan plan, BitmapSource? small)
    {
        double room = Math.Max(p.Width, p.Height) * CropRoom, side = Math.Max(p.Width, p.Height) + 2 * room;
        double left = Math.Max(0, (p.X0 + p.X1 - side) / 2), top = Math.Max(0, (p.Y0 + p.Y1 - side) / 2);
        var part = new Rect(left / cut.Width, top / cut.Height, Math.Min(1 - left / cut.Width, side / cut.Width), Math.Min(1 - top / cut.Height, side / cut.Height));
        var fixes = plan.Of(p.Index).ToList();
        FrameworkElement tail = fixes.FirstOrDefault(plan.Ticked) is { } ticked ? StudioRow.Meta(ticked.Short, Theme.P.Warn)
            : fixes.Count > 0 ? StudioRow.Meta(fixes[0].Short)
            : Theme.Glyph(G.Check, 10, Theme.P.TextFaint);
        var row = new StudioRow(StudioCrop.Of(small, part), TypeQaRows.Name(p), tail);
        row.ToolTip = fixes.Count > 0 ? string.Join("\n", fixes.Select(f => f.Words)) : Tr("고칠 곳 없음", "Nothing to fix");
        row.Picked += () => LetterPicked?.Invoke(p.Index);
        letters[p.Index] = row;
        return row;
    }

    private void Checks(TypeQaReport report)
    {
        column.Group(Tr("검사", "Checks"));
        var all = report.Findings.Select((f, i) => (Finding: f, Key: CheckKey(i))).ToList();
        foreach (var (f, key) in all.Where(x => x.Finding.Verdict != TypeQaVerdict.Pass).OrderBy(x => Rank(x.Finding.Verdict))) column.Add(Check(f, key, all.Count(x => x.Finding.Check == f.Check) > 1));
        var good = all.Where(x => x.Finding.Verdict == TypeQaVerdict.Pass).ToList();
        if (good.Count + report.Skipped.Count == 0) return;
        var end = new StackPanel { Orientation = Orientation.Horizontal };
        end.Children.Add(StudioRow.Meta(good.Count.ToString()));
        chevron = Theme.Glyph(G.Down, 9, Theme.P.TextFaint);
        chevron.Margin = new Thickness(8, 0, 0, 0);
        chevron.RenderTransformOrigin = new System.Windows.Point(.5, .5);
        chevron.RenderTransform = new RotateTransform(open ? 0 : -90);
        end.Children.Add(chevron);
        var whole = new StudioRow(Mark(TypeQaVerdict.Pass), TypeQaVerdict.Name(TypeQaVerdict.Pass), end)
        {
            ToolTip = Tr("통과한 검사와 적용되지 않은 검사", "Checks that passed and checks that did not apply"),
        };
        whole.Picked += () =>
        {
            open = !open;
            Unfold();
        };
        column.Add(whole);
        foreach (var (f, key) in good) passed.Add(Check(f, key, false));
        for (int i = 0; i < report.Skipped.Count; i++)
        {
            var (check, title, reason) = report.Skipped[i];
            passed.Add(Row(SkippedKey(i), TypeQaVerdict.Measured, TypeQaCheckName.Short(check, title), Tr("적용 안 함", "Not applied"), reason));
        }
        foreach (var row in passed) column.Add(row);
        Unfold();
    }

    private void Unfold()
    {
        foreach (var row in passed) row.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        if (chevron?.RenderTransform is not RotateTransform arrow) return;
        double target = open ? 0 : -90;
        turn.Settle(chevron, arrow.Angle - target, offset => arrow.Angle = target + offset);
    }

    private static int Rank(string verdict) => verdict switch
    {
        TypeQaVerdict.Fix => 0,
        TypeQaVerdict.Review => 1,
        _ => 2,
    };

    /// `several`: the check has more than one finding, told apart by what their pictures show.
    private StudioRow Check(TypeQaFinding f, string key, bool several)
    {
        // a table whose rows have no verdict of their own does not say how many are meant
        bool counted = f.Items.Any(row => row.Any(c => c.Key == TypeQaFinding.VerdictColumn));
        int rows = Math.Max(1, f.Open().Count());
        string tail = f.Verdict switch
        {
            TypeQaVerdict.Fix => counted ? rows.ToString() : "",
            TypeQaVerdict.Review => counted ? Tr($"확인 필요 {rows}", $"Check {rows}") : Tr("확인 필요", "Check"),
            TypeQaVerdict.Pass => "",
            _ => TypeQaVerdict.Name(f.Verdict),
        };
        string name = several ? f.Evidence.Count > 0 && f.Evidence[0].Caption is { Length: > 0 } caption ? caption : Tr("전후 수치", "Before and after") : TypeQaCheckName.Short(f);
        return Row(key, f.Verdict, name, tail, f.Title);
    }

    private StudioRow Row(string key, string verdict, string name, string tail, string tip)
    {
        var row = new StudioRow(Mark(verdict), name, StudioRow.Meta(tail)) { ToolTip = Core.Hangul.KeepAll(tip) };
        row.Picked += () => CheckPicked?.Invoke(key);
        checks[key] = row;
        return row;
    }

    private static FrameworkElement Mark(string verdict) => new Border
    {
        Width = DotRoom,
        Child = verdict == TypeQaVerdict.Measured ? null : Point(verdict),
    };

    /// 수정 is filled, 확인 필요 outlined. A measurement or a skipped check leaves its place blank.
    public static Ellipse Point(string verdict) => new()
    {
        Width = Dot,
        Height = Dot,
        Fill = verdict switch
        {
            TypeQaVerdict.Fix => Theme.P.Warn,
            TypeQaVerdict.Pass => Theme.P.Ok,
            _ => null,
        },
        Stroke = verdict == TypeQaVerdict.Review ? Theme.P.Warn : null,
        StrokeThickness = 2,
        VerticalAlignment = VerticalAlignment.Center,
    };
}
