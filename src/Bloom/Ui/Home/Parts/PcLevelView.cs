using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;

namespace Bloom.Ui;

/// The volume, the microphone's, or the brightness of each monitor that lets itself be set, on upright lines beside each
/// other: on a plate of its own, or in 시스템 beside what is pressed there.
internal sealed class PcLevelView : PcView, IHomePart
{
    /// From a plate's edges to several lines beside each other.
    private static readonly Thickness OnPlate = new(HomeSpot.Side, 21, HomeSpot.Side, 12);

    private readonly KeptRows<PcFader, PcLevel> lines;
    private readonly LevelForm? form;

    /// `form`: how they stand in a block (Low, or Column with their keys where there is room); null: they have a plate to
    /// themselves.
    public PcLevelView(PcPart part, PcState pc, LevelForm? form = null) : base(part, pc)
    {
        this.form = form;
        lines = new(this, fader => fader.Knob.ToString(), fader => new PcLevel(fader, pc, Places), (line, fader) => line.Show(fader));
        Read();
    }

    /// How many lines part `part` has now.
    public static int Count(PcPart part, PcState pc) => PcFader.Of(part, pc).Count;

    /// The heights `count` of them have a design for on a plate of their own, whose words are `wide` across.
    public static HomeSpec Size(double wide, int count)
    {
        const int least = 2, most = 9;
        // under each other they need more height than beside the line
        if (count > 1) return HomeSpec.Between(least + 1, most, 4, count * (LevelPlaces.Column + LevelPlaces.ColumnGap) - LevelPlaces.ColumnGap + 2 * HomeSpot.Side).UpTo(6);
        bool narrow = wide + 2 * HomeSpot.Side < LevelPlaces.BesideFrom;
        return HomeSpec.Between(narrow ? least + 1 : least, most, narrow ? 7 : 3, LevelPlaces.PlateLeast).UpTo(6);
    }

    protected override void Read()
    {
        int had = lines.Count;
        lines.Show(PcFader.Of(Part, Pc));
        if (lines.Count != had) InvalidateMeasure();
    }

    public override bool Step(int steps) => PcFader.Step(PcFader.Of(Part, Pc), Pc, steps);

    public bool Pressed => false;

    public bool Lit => false;

    public string Said => Part.Name;

    public (Panel Place, UIElement Over)? Digit => Children.OfType<PcLevel>().First().Digit;

    // ── its place ───────────────────────────────────────────────────────────────────────────────
    /// Whether it is one line that has the whole plate.
    private bool Alone => form is null && lines.Count < 2;

    /// A brightness has no keys: on its own plate its line goes down to the foot, in 시스템 it is as long as those beside it.
    private LevelPlaces Places(Size room)
    {
        bool keyed = form is not null || Part != PcPart.Brightness;
        return Alone ? LevelPlaces.OnPlate(room, keyed) : LevelPlaces.InBlock(new Rect(room), form ?? LevelForm.Column, keyed);
    }

    private Rect LineAt(int i, Size size)
    {
        var free = Alone ? default : form is { } inBlock ? LevelPlaces.Past(inBlock) : OnPlate;
        double gap = form == LevelForm.Low ? LevelPlaces.LowGap : LevelPlaces.ColumnGap;
        double wide = Math.Max(0, (size.Width - free.Left - free.Right + gap) / Math.Max(1, lines.Count) - gap);
        return new Rect(free.Left + i * (wide + gap), free.Top, wide, Math.Max(0, size.Height - free.Top - free.Bottom));
    }

    protected override double Own(double width) => HomeGrid.High(width < LevelPlaces.BesideFrom || lines.Count > 1 ? 4 : 3);

    protected override void Lay(Size room)
    {
        for (int i = 0; i < Children.Count; i++) Children[i].Measure(LineAt(i, room).Size);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (int i = 0; i < Children.Count; i++) Children[i].Arrange(LineAt(i, finalSize));
        return finalSize;
    }
}
