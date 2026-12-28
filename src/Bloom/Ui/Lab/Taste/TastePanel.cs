using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Extract Taste's right column over what was taken out: the chosen colour with its hex to type into and where it is
/// used, the chosen font with its weights, the chosen piece; or, with nothing chosen, the taste's rules and its type
/// scale. While something is made, its steps stand under that.
internal sealed class TastePanel(StudioProps page, ILabHost host)
{
    private const double SampleMost = 30, SampleLeast = 11, SizeWidth = 32, TitleSwatch = 22, WeightWidth = 40, WeightSize = 17;

    /// Another hex was typed for the chosen colour.
    public Action<TasteColor, string>? Recolour { get; init; }

    /// Nothing is chosen: what the taste is. `stopped`: why its run ended before its end.
    public void ShowAll(string name, TasteSummary summary, string? stopped)
    {
        page.Clear().Title(name);
        if (stopped is not null) page.Section(Tr("멈춘 이유", "Why it stopped"), null, StudioProps.Selectable(stopped));
        if (summary.Feels.Length > 0) page.Section(Tr("느낌", "Feel"), null, StudioProps.Selectable(summary.Feels));
        if (summary.Rules.Count > 0) page.Section(Tr("규칙", "Rules"), null, [.. summary.Rules.Select(Rule)]);
        if (summary.Avoid.Length > 0) page.Section(Tr("피할 것", "Avoid"), null, StudioProps.Selectable(summary.Avoid));
        if (summary.Scale.Count > 0) page.Section(Tr("글자 크기 단계", "Type scale"), null, [.. summary.Scale.Select(Step)]);
    }

    private static TextBox Rule(string rule, int index)
    {
        var line = StudioProps.Selectable(rule);
        line.Margin = new Thickness(0, index > 0 ? 6 : 0, 0, 0);
        return line;
    }

    /// One size of the type scale: its px, words set in it, its role. The tooltip has the rest of it.
    private static UIElement Step(TasteStep step)
    {
        var row = new DockPanel { MinHeight = 28, Margin = new Thickness(0, 2, 0, 2), ToolTip = Spec(step), Background = System.Windows.Media.Brushes.Transparent };
        var px = StudioRow.Meta(step.Px.ToString("0.#", CultureInfo.InvariantCulture));
        px.Width = SizeWidth;
        row.Children.Add(px);
        var role = StudioRow.Meta(step.Role);
        role.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(role, Dock.Right);
        row.Children.Add(role);
        row.Children.Add(Theme.T(Sample, Math.Clamp(step.Px / 2, SampleLeast, SampleMost), Theme.P.Text, FontWeight.FromOpenTypeWeight(Math.Clamp(step.Weight, 1, 999))));
        return row;
    }

    private static string Sample => Tr("다람쥐 Ag", "Quick Ag");

    /// "Display, 900, 72/68, -0.045em".
    internal static string Spec(TasteStep step)
    {
        string size = step.Px.ToString("0.#", CultureInfo.InvariantCulture) + (step.Line is { } line ? "/" + line.ToString("0.#", CultureInfo.InvariantCulture) : "");
        return string.Join(", ", new[] { step.Role, step.Weight.ToString(CultureInfo.InvariantCulture), size, step.Tracking }.Where(s => s.Length > 0));
    }

    public void ShowPiece(TastePiece piece, string size)
    {
        string name = TasteBoards.ShortName(piece.Name);
        page.Clear().Title(name, null, StudioLook.Key(G.NewWindow, Tr("크게 보기", "Open"), _ => host.Open(piece.Shot)));
        var lines = new List<UIElement> { StudioProps.Line(Tr("크기", "Size"), StudioRow.Meta(size)) };
        if (piece.Name.Length > name.Length) lines.Insert(0, StudioProps.Words(piece.Name[name.Length..].TrimStart(' ', '·')));
        page.Section(null, null, [.. lines]);
        page.Foot(StudioProps.Two(
            StudioLook.Big(G.Copy, Tr("복사", "Copy"), () =>
            {
                if (LabClipboard.Picture(host, piece.Shot)) host.Toast(LabClipboard.Done);
            }, main: false),
            StudioLook.Big(G.Save, Tr("PNG 저장", "Save PNG"), () => LabSave.Png(host, piece.Shot, piece.Id + ".png"))));
    }

    /// `found`: some piece shows the colour; `types`: its hex can be typed into now.
    public void ShowColour(TasteColor c, bool found, bool types)
    {
        string hex = c.Hex.ToUpperInvariant();
        page.Clear().Title(c.Role.Length > 0 ? c.Role : hex, null, StudioLook.CopyKey(Tr("HEX 복사", "Copy hex"), () => LabClipboard.Text(host, hex)), StudioColour.Swatch(c.Hex, TitleSwatch));
        var tail = StudioRow.Meta("hex");
        page.Section(Tr("색", "Color"), null, types ? StudioColour.Field(hex, next => Recolour?.Invoke(c, next), tail) : new StudioField(null, hex, null, tail));
        var use = new List<UIElement>();
        if (c.Use.Length > 0) use.Add(StudioProps.Words(c.Use));
        if (!found) use.Add(StudioProps.Words(Tr("조각 이미지에서는 찾지 못한 색입니다.", "This color was not found in the pieces."), faint: true));
        if (use.Count > 0) page.Section(Tr("용도", "Use"), null, [.. use]);
    }

    public void ShowFont(TasteFont f)
    {
        page.Clear().Title(f.Family, null, null, TasteFace.Mark(f));
        if (f.Use.Length > 0) page.Section(Tr("용도", "Use"), null, StudioProps.Words(f.Use));
        var lines = new List<UIElement>();
        foreach (int weight in f.Weights)
        {
            var row = new DockPanel { Height = 32 };
            var number = StudioRow.Meta(weight.ToString(CultureInfo.InvariantCulture));
            number.Width = WeightWidth;
            row.Children.Add(number);
            row.Children.Add(TasteFace.Words(Sample, f.Family, weight, WeightSize, Theme.P.Text));
            lines.Add(row);
        }
        if (!TasteFace.Here(f.Family)) lines.Add(StudioProps.Words(Tr("이 PC에 없는 글꼴이라 다른 글꼴로 표시됩니다.", "This PC does not have the font, so another one is shown."), faint: true));
        if (lines.Count > 0) page.Section(Tr("굵기", "Weights"), null, [.. lines]);
    }

    /// Something is made: its steps under what is shown, and 정지 at the foot.
    public void Working(StudioProgress steps, Action stop)
    {
        page.Section(Tr("만드는 중", "Working"), steps.Whole, steps);
        page.Foot(StudioLook.Big(G.Stop, Tr("정지", "Stop"), stop, main: false));
    }
}
