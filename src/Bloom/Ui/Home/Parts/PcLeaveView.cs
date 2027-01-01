using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// The ways of leaving the PC (PcEnding) as keys beside each other on a plate of their own, in one line or, on a higher one,
/// in two.
internal sealed class PcLeaveView : PcView, IHomePart
{
    private const double GlyphSize = 17, GlyphHigh = 20, NameSize = 12, NameGap = 3;

    /// From the plate's sides to the keys, and round one to its plane.
    private const double Side = 8;
    private static readonly Thickness Round = new(2, 4, 2, 4);

    /// From this height on they stand in two lines, and from this width of one on it has its name.
    private const double TwoFrom = 120, NamedFrom = 62;

    /// The narrowest plate.
    private const double Least = 2 * Side + 4 * 28;

    private readonly List<InvokeBorder> keys = [];
    private readonly List<TextBlock> names = [];
    private List<PcEnding> shown = [];

    public PcLeaveView(PcState pc) : base(PcPart.Power, pc) => Read();

    /// One of its keys was pressed.
    public event Action<PcEnding>? Leaves;

    /// The heights it has a design for where the words of a block are `wide` across: too narrow for four names it comes in two
    /// lines.
    public static HomeSpec Size(double wide)
    {
        const int least = 1, most = 3;
        bool narrow = wide + 2 * (HomeSpot.Side - Side) < 4 * NamedFrom;
        return HomeSpec.Between(least, most, narrow ? most : least, Least);
    }

    protected override void Read()
    {
        var all = PcEnding.All(Pc);
        if (all.SequenceEqual(shown)) return;
        shown = all;
        Children.Clear();
        keys.Clear();
        names.Clear();
        foreach (var ending in all)
        {
            var name = Theme.T(ending.Name, NameSize, Theme.P.TextDim);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Margin = new Thickness(0, NameGap, 0, 0);
            var glyph = Theme.Glyph(ending.Glyph, GlyphSize, Theme.P.TextDim);
            glyph.Height = GlyphHigh;
            var key = new InvokeBorder(() => Leaves?.Invoke(ending))
            {
                CornerRadius = Radii.Tile,
                Child = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { glyph, name } },
                ToolTip = ending.Name,
                IsEnabled = ending.Can,
                Opacity = ending.Can ? 1 : ButtonLook.Unusable,
            };
            AutomationProperties.SetName(key, ending.Name);
            key.TakePointer(plane: true);
            names.Add(name);
            keys.Add(key);
            Children.Add(key);
        }
        InvalidateMeasure();
    }

    // ── what it says ────────────────────────────────────────────────────────────────────────────
    public bool Pressed => false;

    public bool Lit => false;

    public string Said => Part.Name;

    public (Panel Place, UIElement Over)? Digit => null;

    protected override bool Whole => false;

    // ── its place ───────────────────────────────────────────────────────────────────────────────
    protected override double Own(double width) => HomeGrid.High(2);

    private Rect KeyAt(int i, Size size)
    {
        int lines = size.Height >= TwoFrom ? 2 : 1, across = (keys.Count + lines - 1) / lines;
        double wide = (size.Width - 2 * Side) / across, high = size.Height / lines;
        return new Rect(Side + i % across * wide + Round.Left, i / across * high + Round.Top, Math.Max(0, wide - Round.Left - Round.Right), high - Round.Top - Round.Bottom);
    }

    protected override void Lay(Size room)
    {
        for (int i = 0; i < keys.Count; i++)
        {
            var at = KeyAt(i, room);
            names[i].Visibility = at.Width + Round.Left + Round.Right < NamedFrom ? Visibility.Collapsed : Visibility.Visible; // its icon alone then, in the middle
            keys[i].Measure(at.Size);
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (int i = 0; i < keys.Count; i++) keys[i].Arrange(KeyAt(i, finalSize));
        return finalSize;
    }
}
