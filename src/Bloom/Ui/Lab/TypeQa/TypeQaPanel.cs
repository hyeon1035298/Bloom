using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Type QA's right column over a measured picture: the chosen letter's place, the room before it, its size and height,
/// each typed into where the letters are moved here; or, with nothing chosen, what the checks came to. Under either, what
/// is to be put right with a tick before each, and at the foot 옮기고 다시 재기.
internal sealed class TypeQaPanel(StudioProps page, ILabHost host)
{
    private readonly StackPanel list = new();
    private readonly List<Action> follow = new();

    /// Something was ticked or not, or an amount typed.
    public Action? Changed { get; init; }

    /// 옮기고 다시 재기.
    public Action? Run { get; init; }

    /// Nothing is chosen: what was measured by its name and size, the count of each verdict, and why the run ended early.
    public void ShowAll(TypeQaRound round, string name, string size, TypeQaPlan? plan, bool moves, string? stopped)
    {
        follow.Clear();
        page.Clear().Title(name, size, StudioLook.Key(G.NewWindow, Tr("크게 보기", "Open"), _ => host.Open(round.Picture)));
        if (stopped is not null) page.Section(Tr("멈춘 이유", "Why it stopped"), null, StudioProps.Selectable(stopped));
        page.Section(Tr("검사 결과", "Check results"), null, [.. new[] { TypeQaVerdict.Pass, TypeQaVerdict.Fix, TypeQaVerdict.Review }.Select(v => Count(v, round.Parsed.Count(v)))]);
        Fixes(plan, moves);
    }

    private static UIElement Count(string verdict, int n)
    {
        var line = new DockPanel { Height = 28 };
        var number = Theme.T(n.ToString(CultureInfo.InvariantCulture), TextSize.Row, Theme.P.Text, Theme.Semi, false);
        DockPanel.SetDock(number, Dock.Right);
        line.Children.Add(number);
        var dot = TypeQaColumn.Point(verdict);
        dot.Margin = new Thickness(2, 0, 11, 0);
        line.Children.Add(dot);
        line.Children.Add(Theme.T(TypeQaVerdict.Name(verdict), TextSize.Row, Theme.P.Text, Theme.Regular));
        return line;
    }

    /// A letter: `order` its place in its line (from 1), `room` what was measured before it.
    public void ShowLetter(TypeQaPiece p, int order, TypeQaGap? room, TypeQaPlan plan, bool moves)
    {
        // a field hands its value over when it is left, which may be after another letter was chosen: it is always this one's
        void Entered(Action put)
        {
            put();
            Changed?.Invoke();
        }
        void Put(TypeQaFixKind kind, double amount) => Entered(() => plan.Put(p, kind, amount));
        follow.Clear();
        page.Clear().Title(TypeQaRows.Name(p), Tr($"{p.Line}줄 {order}번째", $"Line {p.Line}, no. {order}"));
        page.Section(Tr("자리", "Place"), null, StudioProps.Pairs(
            Field("X", p.X0, moves ? x => Entered(() => plan.PutLeft(p, x)) : null, () => plan.Target(p) is { } t && Math.Round(t.X) != p.X0 ? t.X : null),
            Field("Y", p.Y0, moves ? y => Entered(() => plan.PutTop(p, y)) : null, () => plan.Target(p) is { } t && Math.Round(t.Y) != p.Y0 ? t.Y : null),
            Field("W", p.Width, null, () => null),
            Field("H", p.Height, null, () => null)));
        var fields = new List<UIElement>();
        if (room is not null)
            fields.Add(Field(Tr("왼쪽", "Left"), room.Room, moves ? wide => Put(TypeQaFixKind.Space, Math.Round(wide - room.Room, 1)) : null,
                () => plan.Amount(p.Index, TypeQaFixKind.Space) is { } a ? room.Room + a : null,
                Tr("앞 글자와의 빈 간격, 글자 높이 기준 평균", "The empty width before this letter, averaged over its height"), warns: true));
        fields.Add(Field(Tr("크기", "Size"), 100, moves ? percent => Put(TypeQaFixKind.Size, Math.Clamp(percent / 100, TypeQaPlan.LeastSize, TypeQaPlan.MostSize)) : null, () => plan.Amount(p.Index, TypeQaFixKind.Size) * 100, warns: true, percent: true));
        fields.Add(Field(Tr("위아래", "Up, down"), 0, moves ? y => Put(TypeQaFixKind.Level, Math.Round(y, 1)) : null, () => plan.Amount(p.Index, TypeQaFixKind.Level),
            Tr("음수면 위로, 양수면 아래로", "Negative moves up, positive moves down"), warns: true));
        if (p.Baseline is { } line) fields.Add(Field(Tr("기준선", "Baseline"), line, null, () => null));
        page.Section(Tr("간격과 크기", "Spacing and size"), null, StudioProps.Pairs([.. fields]));
        Fixes(plan, moves);
    }

    /// A measured value with what it is to become at its end. What is typed is what it is to become; the measured value
    /// stays. `warns`: ringed while there is something to put right.
    private StudioField Field(string label, double value, Action<double>? take, Func<double?> next, string? tip = null, bool warns = false, bool percent = false)
    {
        string unit = percent ? "%" : "";
        string Text(double v) => (percent ? v.ToString("0.#", CultureInfo.InvariantCulture) : TypeQaFix.Whole(v)) + unit;
        var after = StudioRow.Meta("", Theme.P.Warn);
        var field = new StudioField(label, Text(value), take is null ? null : typed =>
        {
            if (double.TryParse(typed.TrimEnd('%', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) take(v);
            return false;
        }, after)
        { ToolTip = tip };
        void Follow()
        {
            after.Text = next() is { } n ? Text(n) : "";
            if (warns) field.Warned = after.Text.Length > 0;
        }
        follow.Add(Follow);
        Follow();
        return field;
    }

    /// The amounts beside the letter's values, the ticks and the foot, as they are now.
    public void Refresh(TypeQaPlan plan, bool moves)
    {
        foreach (var f in follow) f();
        Fill(plan, moves);
    }

    private void Fixes(TypeQaPlan? plan, bool moves)
    {
        list.Children.Clear();
        if (plan is null || plan.Fixes.Count == 0 && !moves) return;
        page.Section(Tr("고칠 곳", "To fix"), null, list);
        Fill(plan, moves);
    }

    private void Fill(TypeQaPlan plan, bool moves)
    {
        list.Children.Clear();
        foreach (var f in plan.Fixes)
        {
            string? tail = f.Verdict == TypeQaVerdict.Review ? TypeQaVerdict.Name(f.Verdict) : null;
            if (!moves)
            {
                list.Children.Add(StudioProps.Line($"{f.Letter}  {f.Words}", StudioRow.Meta(tail ?? "")));
                continue;
            }
            var line = new StudioCheck(plan.Ticked(f), f.Words, f.Letter, tail, f.Kind == TypeQaFixKind.Space ? Tr("같은 줄의 뒤 글자도 함께 움직입니다", "The letters after it on the line move with it") : null);
            line.Ticked += on =>
            {
                plan.Tick(f, on);
                Changed?.Invoke();
            };
            list.Children.Add(line);
        }
        if (plan.Fixes.Count == 0) list.Children.Add(StudioProps.Words(Tr("고치거나 확인할 곳이 없습니다", "Nothing to fix or check"), faint: true));
        if (!moves) return;
        int n = plan.Count;
        if (n > 0) page.Foot(StudioLook.Big(null, Tr($"{n}곳 옮기고 다시 재기", $"Move {n} and measure again"), () => Run?.Invoke()));
        else page.Foot(StudioProps.Words(Tr("고칠 곳을 선택하거나 글자를 옮기면 다시 잴 수 있습니다.", "Tick what to fix or move a letter to measure again."), faint: true));
    }
}
