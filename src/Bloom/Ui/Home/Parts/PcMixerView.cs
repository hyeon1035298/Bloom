using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;

namespace Bloom.Ui;

/// The mixer: the volume of everything, and under it that of each program that plays sound, a row each with a hairline
/// between two (MixerRow).
internal sealed class PcMixerView : PcPartView
{
    /// How wide the place is at its start whose middle the pictures of the rows stand on, in the system window.
    public const double Column = 52;

    /// A hairline, and how far from both sides it stays.
    private const double Thick = 1, Inset = 7;

    /// The room over and under the picture in a low row.
    private const double Spare = 11;

    private readonly List<MixerRow> rows = [];
    private readonly TextBlock none;

    public PcMixerView(PcState pc) : base(PcPart.Mixer, pc)
    {
        none = Theme.T("", PcText.Window.Words, Theme.P.TextFaint);
        none.TextWrapping = TextWrapping.Wrap;
        Children.Add(none);
        Read();
    }

    protected override void Read()
    {
        none.Text = Pc.Mixer is null ? PcWords.Checking : Tr("소리를 내는 앱이 없습니다", "No apps are playing sound");
        bool other = MixerRow.Match(Children, rows, PcFader.Mixer(Pc), Pc);
        none.Visibility = rows.Count > 1 ? Visibility.Collapsed : Visibility.Visible;
        if (other) Regrow();
    }

    protected override (double Over, double Under) Free => (Spare, Spare);

    /// Where no program plays, the words that say so have a row.
    private int Count => Math.Max(2, rows.Count);

    protected override double Own(double width) => Count * MixerLines.Row(width) + (Count - 1) * Thick;

    /// How high a row is where the view is given less than its own height.
    private double High(Size room) => Math.Max(0, Math.Min(MixerLines.Row(room.Width), (room.Height - (Count - 1) * Thick) / Count));

    protected override void Lay(Size room)
    {
        var lines = MixerLines.On(room.Width);
        var each = new Size(room.Width, High(room));
        foreach (var row in rows)
        {
            row.Lines = lines;
            row.Measure(each);
        }
        none.Measure(new Size(Math.Max(0, lines.End - lines.Name), each.Height));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        var lines = MixerLines.On(finalSize.Width);
        double high = High(finalSize);
        for (int i = 0; i < rows.Count; i++) rows[i].Arrange(new Rect(0, i * (high + Thick), finalSize.Width, high));
        none.Arrange(new Rect(lines.Name, high + Thick, Math.Max(0, lines.End - lines.Name), high));
        InvalidateVisual();
        return finalSize;
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        double high = High(RenderSize), wide = ActualWidth - 2 * Inset;
        if (wide <= 0 || high <= 0) return;
        for (int i = 1; i < Count; i++)
        {
            double y = i * (high + Thick) - Thick;
            dc.PushGuidelineSet(new GuidelineSet(null, [y, y + Thick]));
            dc.DrawRectangle(Theme.P.Rule, null, new Rect(Inset, y, wide, Thick));
            dc.Pop();
        }
    }
}
