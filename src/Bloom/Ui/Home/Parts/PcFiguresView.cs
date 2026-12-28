using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// What the PC does now in two large numbers (PcFigure): the processor and the memory, or what the network brings and takes.
internal sealed class PcFiguresView : PcPartView
{
    private const double NumberSize = 27, NumberHigh = 32, LabelHigh = 18, NoneSize = 13;

    private const double High = NumberHigh + LabelHigh;

    private readonly (TextBlock Number, TextBlock Label)[] figures;
    private readonly TextBlock none = Theme.T(PcWords.NotConnected, NoneSize, Theme.P.TextFaint);

    public PcFiguresView(PcPart part, PcState pc) : base(part, pc)
    {
        string? unit = part == PcPart.Load ? "%" : null;
        figures = [.. Enumerable.Range(0, 2).Select(_ => (Figure.Of("", NumberSize, Theme.P.Text, unit), Theme.T("", PcText.Window.Words, Theme.P.TextFaint)))];
        foreach (var (number, label) in figures)
        {
            number.VerticalAlignment = VerticalAlignment.Center;
            Children.Add(number);
            Children.Add(label);
        }
        Children.Add(none);
        Read();
    }

    protected override void Read()
    {
        var now = Part == PcPart.Load ? PcFigure.Load(Pc.Cpu, Pc.Memory) : PcFigure.Speed(Pc.Traffic);
        none.Visibility = now is null ? Visibility.Visible : Visibility.Hidden;
        for (int i = 0; i < figures.Length; i++)
        {
            var (number, label) = figures[i];
            number.Visibility = label.Visibility = now is null ? Visibility.Hidden : Visibility.Visible;
            if (now is null) continue;
            Figure.Set(number, now[i].Number);
            label.Text = now[i].Label;
        }
    }

    protected override (double Over, double Under) Free => (6, 4);

    protected override double Own(double width) => High;

    protected override void Lay(Size room)
    {
        var half = new Size(room.Width / 2, room.Height);
        foreach (var (number, label) in figures)
        {
            number.Measure(half);
            label.Measure(half);
        }
        none.Measure(room);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double half = finalSize.Width / 2, top = (finalSize.Height - High) / 2;
        for (int i = 0; i < figures.Length; i++)
        {
            figures[i].Number.Arrange(new Rect(i * half, top, half, NumberHigh));
            figures[i].Label.Arrange(new Rect(i * half, top + NumberHigh, half, LabelHigh));
        }
        none.Arrange(new Rect(finalSize));
        return finalSize;
    }
}
