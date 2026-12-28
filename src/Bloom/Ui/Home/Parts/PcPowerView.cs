using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.App;

namespace Bloom.Ui;

/// The ways of leaving the PC (PcEnding) as small keys beside each other, named when pointed at.
internal sealed class PcPowerView : PcPartView
{
    private const double Key = 32, GlyphSize = 14, StepMost = 72;

    private readonly List<InvokeBorder> keys = [];
    private List<PcEnding> shown = [];

    public PcPowerView(PcState pc) : base(PcPart.Power, pc) => Read();

    /// One of its keys was pressed.
    public event Action<PcEnding>? Pressed;

    protected override void Read()
    {
        var all = PcEnding.All(Pc);
        if (all.SequenceEqual(shown)) return;
        shown = all;
        foreach (var key in keys) Children.Remove(key);
        keys.Clear();
        keys.AddRange(all.Select(KeyOf));
        foreach (var key in keys) Children.Add(key);
        InvalidateMeasure();
    }

    private InvokeBorder KeyOf(PcEnding ending)
    {
        var key = ButtonLook.Quiet(new InvokeBorder(() => Pressed?.Invoke(ending))
        {
            Width = Key,
            Height = Key,
            CornerRadius = Radii.Control(Key),
            Child = Theme.Glyph(ending.Glyph, GlyphSize, Theme.P.TileOff),
            ToolTip = ending.Name,
            IsEnabled = ending.Can,
            Opacity = ending.Can ? 1 : ButtonLook.Unusable,
        });
        key.TakePointer();
        key.TakeKeyboard();
        return key;
    }

    protected override (double Over, double Under) Free => (0, 0);

    protected override double Own(double width) => Key;

    protected override Size ArrangeOverride(Size finalSize)
    {
        double step = Math.Min((finalSize.Width - Key) / Math.Max(1, keys.Count - 1), StepMost), top = (finalSize.Height - Key) / 2;
        for (int i = 0; i < keys.Count; i++) keys[i].Arrange(new Rect(i * step, top, Key, Key));
        return finalSize;
    }
}
