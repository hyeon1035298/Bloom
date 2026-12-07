using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// Type QA's result (direction A's two columns). Left: the verdict counts of the round shown, the round chips (원본,
/// r01 … with their 수정, "결과" on the result round) and the round's picture with [전 | 후]; under them what is under way
/// or why it stopped. Right: the cards of the checks that need a look, then 통과 N개 보기 for the rest and the checks
/// the input had nothing for.
internal sealed class TypeQaResultPanel : Grid
{
    private const int PictureDecodeWidth = 1600;
    private const double PictureMaxHeight = 460;

    private readonly Action<string> open;
    private readonly StackPanel left = new(), right = new();
    private IReadOnlyList<TypeQaRound> rounds = [];
    private int shown = -1, best = -1;
    private bool before, showPassed;
    private string? status, error, input;

    /// A round chip was picked: the index into the rounds given.
    public event Action<int>? Picked;

    public TypeQaResultPanel(Action<string> open)
    {
        this.open = open;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(TypeQaLook.Gap) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Children.Add(left);
        SetColumn(right, 2);
        Children.Add(right);
    }

    /// Shows `rounds` with `shownIndex` open and `bestIndex` marked 결과; `status`: what is under way (null when nothing
    /// runs), `error`: why the run stopped (the engine's own words for an input it refused), `input`: the picture shown
    /// before any round has a report.
    public void Show(IReadOnlyList<TypeQaRound> rounds, int shownIndex, int bestIndex, string? status, string? error, string? input)
    {
        if (shownIndex != shown) before = false;
        this.rounds = rounds;
        shown = shownIndex;
        best = bestIndex;
        this.status = status;
        this.error = error;
        this.input = input;
        Draw();
    }

    private void Draw()
    {
        left.Children.Clear();
        right.Children.Clear();
        var round = shown >= 0 && shown < rounds.Count ? rounds[shown] : null;
        if (round is not null)
        {
            left.Children.Add(Counts(round.Parsed));
            left.Children.Add(Chips(round));
            left.Children.Add(Picture(round.Picture, round.Number == 0 ? Tr("원본", "Original") : before ? Tr($"보정 {round.Number} 전", $"Before correction {round.Number}") : Tr($"보정 {round.Number} 후", $"After correction {round.Number}")));
        }
        else if (input is not null) left.Children.Add(Picture(input, Tr("원본", "Original")));
        if (status is not null) left.Children.Add(Working(status));
        if (error is not null) left.Children.Add(TypeQaLook.Card(Selectable(error), new Thickness(16, 14, 16, 14)));
        if (round is not null) Checks(round.Parsed);
    }

    private UIElement Counts(TypeQaReport r)
    {
        var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3, Margin = new Thickness(0, 0, 0, 14) };
        foreach (string verdict in new[] { TypeQaVerdict.Pass, TypeQaVerdict.Fix, TypeQaVerdict.Review })
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(TypeQaLook.Dot(TypeQaLook.VerdictBrush(verdict)));
            var n = Theme.T(r.Count(verdict).ToString(System.Globalization.CultureInfo.InvariantCulture), 22, Theme.P.Text, Theme.Semi, false);
            n.Margin = new Thickness(10, 0, 8, 0);
            row.Children.Add(n);
            row.Children.Add(Theme.T(TypeQaVerdict.Name(verdict), TypeQaLook.Body, Theme.P.TextDim, Theme.Regular, false));
            var card = TypeQaLook.Card(row, new Thickness(16, 12, 16, 12));
            card.Margin = new Thickness(verdict == TypeQaVerdict.Pass ? 0 : 5, 0, verdict == TypeQaVerdict.Review ? 0 : 5, 0);
            grid.Children.Add(card);
        }
        return grid;
    }

    private UIElement Chips(TypeQaRound round)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 10), LastChildFill = false };
        if (round.From >= 0)
        {
            var pick = new Segmented([("before", Tr("보정 전", "Before correction")), ("after", Tr("보정 후", "After correction"))], before ? "before" : "after");
            pick.Picked += v =>
            {
                before = v == "before";
                Draw();
            };
            DockPanel.SetDock(pick, Dock.Right);
            row.Children.Add(pick);
        }
        var chips = new WrapPanel();
        for (int i = 0; i < rounds.Count; i++)
        {
            var r = rounds[i];
            var line = new StackPanel { Orientation = Orientation.Horizontal };
            line.Children.Add(Theme.Label(TypeQaRounds.Label(r.Number), TypeQaLook.Small, Theme.P.Text, Theme.Semi, inBorder: true));
            var count = Theme.Label($"{TypeQaVerdict.Name(TypeQaVerdict.Fix)} {r.Parsed.Fixes}", TypeQaLook.Small, Theme.P.TextDim, Theme.Regular, inBorder: true);
            count.Margin = new Thickness(7, 0, 0, 0);
            line.Children.Add(count);
            if (i == best && rounds.Count > 1)
            {
                var mark = new SmoothBorder
                {
                    Child = Theme.Label(Tr("결과", "Result"), 11, Theme.P.AccentInk, Theme.Semi, inBorder: true),
                    Background = Theme.P.Accent,
                    CornerRadius = Radii.Control(5, 18),
                    Height = 18,
                    Padding = new Thickness(6, 0, 6, 0),
                    Margin = new Thickness(7, 0, 0, 0),
                    VerticalAlignment = VerticalAlignment.Center,
                };
                line.Children.Add(mark);
            }
            bool on = i == shown;
            var chip = new SmoothBorder
            {
                Child = line,
                Height = 30,
                Padding = new Thickness(11, 0, 9, 0),
                Margin = new Thickness(0, 0, 6, 0),
                CornerRadius = Radii.Control(8, 30),
                Background = on ? Theme.P.Edge : Theme.P.Card,
                BorderBrush = on ? Theme.P.Accent : Brushes.Transparent,
                BorderThickness = new Thickness(1),
                Cursor = Cursors.Hand,
            };
            int index = i;
            chip.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                Picked?.Invoke(index);
            };
            chips.Children.Add(chip);
        }
        row.Children.Add(chips);
        return row;
    }

    /// `after`: the round's picture; with [전] picked, the picture of the round it moved glyphs of shows instead.
    private UIElement Picture(string after, string name)
    {
        var round = shown >= 0 && shown < rounds.Count ? rounds[shown] : null;
        string file = before && round is { From: >= 0 } && rounds.FirstOrDefault(r => r.Number == round.From) is { } src ? src.Picture : after;
        var grid = new Grid();
        if (ChatView.TryLoadPicture(file, PictureDecodeWidth) is { } pic)
        {
            var image = new Image { Source = pic, Stretch = Stretch.Uniform, MaxHeight = PictureMaxHeight, Cursor = Cursors.Hand };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            image.MouseLeftButtonUp += (_, e) =>
            {
                open(file);
                e.Handled = true;
            };
            grid.Children.Add(new Border { Child = image, Padding = new Thickness(12, 30, 12, 12) });
        }
        else grid.Children.Add(Line(Path.GetFileName(file), Theme.P.TextFaint));
        var label = Theme.T(name, 11.5, Theme.P.TextFaint, Theme.Medium, false);
        label.Margin = new Thickness(14, 10, 0, 0);
        label.VerticalAlignment = VerticalAlignment.Top;
        label.HorizontalAlignment = HorizontalAlignment.Left;
        grid.Children.Add(label);
        var card = TypeQaLook.Card(grid, new Thickness(0));
        card.Background = Theme.P.Well;
        card.Margin = new Thickness(0, 0, 0, 12);
        return card;
    }

    private void Checks(TypeQaReport r)
    {
        var open = r.Findings.Where(f => f.Verdict is TypeQaVerdict.Fix or TypeQaVerdict.Review)
            .OrderBy(f => f.Verdict == TypeQaVerdict.Fix ? 0 : 1).ToList();
        var rest = r.Findings.Except(open).ToList();
        var head = new DockPanel { Margin = new Thickness(0, 0, 0, 10), LastChildFill = false };
        var count = Theme.T(Tr($"검사 {r.Findings.Count}개 가운데 볼 것 {open.Count}개", $"{r.Findings.Count} checks, {open.Count} to look at"), TypeQaLook.Small + 0.5, Theme.P.TextDim, Theme.Medium, false);
        head.Children.Add(count);
        if (rest.Count + r.Skipped.Count > 0)
        {
            string label = showPassed ? Tr("통과 접기", "Hide passed") : Tr($"통과 {rest.Count}개 보기", $"Show {rest.Count} passed");
            var toggle = new LabGhostButton(null, label, () =>
            {
                showPassed = !showPassed;
                Draw();
            });
            DockPanel.SetDock(toggle, Dock.Right);
            head.Children.Insert(0, toggle);
        }
        right.Children.Add(head);
        foreach (var f in open) right.Children.Add(new TypeQaCheckCard(f, this.open));
        if (open.Count == 0) right.Children.Add(Line(Tr("고치거나 확인할 곳이 없습니다", "Nothing to fix or check"), Theme.P.TextDim));
        if (!showPassed) return;
        foreach (var f in rest) right.Children.Add(new TypeQaCheckCard(f, this.open));
        foreach (var (check, title, reason) in r.Skipped)
            right.Children.Add(Line(Tr($"적용 안 함, {check} {title}, {reason}", $"Not applied, {check} {title}, {reason}"), Theme.P.TextFaint));
    }

    /// What is under way, after a turning ring.
    private static StackPanel Working(string text)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(2, 4, 0, 10) };
        row.Children.Add(new WorkRing(12, 1.5, Theme.P.Accent) { VerticalAlignment = VerticalAlignment.Center });
        var t = TypeQaLook.Text(text, TypeQaLook.Small + 0.5, Theme.P.TextDim);
        t.Margin = new Thickness(8, 0, 0, 0);
        t.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(t);
        return row;
    }

    private static TextBlock Line(string text, Brush color)
    {
        var t = TypeQaLook.Text(text, TypeQaLook.Small + 0.5, color);
        t.Margin = new Thickness(2, 4, 0, 10);
        return t;
    }

    /// Text the user can select and copy (the engine's message carries a command to run again).
    private static TextBox Selectable(string text) => new()
    {
        Text = text,
        IsReadOnly = true,
        TextWrapping = TextWrapping.Wrap,
        FontFamily = Theme.Sans,
        FontSize = TypeQaLook.Small + 0.5,
        Foreground = Theme.P.Text,
        SelectionBrush = Theme.P.Selection,
        Background = Brushes.Transparent,
        BorderThickness = new Thickness(0),
        Template = Launcher.BareTextBox(),
    };
}
