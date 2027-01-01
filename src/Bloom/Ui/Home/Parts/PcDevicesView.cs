using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using static Bloom.Native.SystemControl;

namespace Bloom.Ui;

/// What the sound comes out of, on a plate of its own: a line for each device, the one in use on a ground of its own, and a
/// press on another changes to it.
internal sealed class PcDevicesView : PcView, IHomePart
{
    private const double GlyphSize = 16, NameSize = TextSize.Row;

    /// From a plate's side to a line's plane, and on that to the glyph and to the name.
    private const double PlaneIn = 8, GlyphFrom = HomeSpot.Side - PlaneIn, NameFrom = GlyphFrom + 28;

    /// The most lines there are, how wide the plate is at the least, and under what height it is a strip that says the one in
    /// use.
    private const int Most = 6;
    private const double Least = 128, ListFrom = 90;

    private readonly List<InvokeBorder> lines = [];
    private IReadOnlyList<AudioDevice> listed = [];

    public PcDevicesView(PcState pc) : base(PcPart.Output, pc) => Read();

    /// The heights `count` devices have a design for.
    public static HomeSpec Size(int count) => HomeSpec.Between(1, Math.Clamp(count, 1, Most), Math.Clamp(count, 1, Most), Least);

    /// Whether there is room on a plate for more than the one in use, where there are others.
    public static bool Lists(double high, int count) => count > 1 && high >= ListFrom;

    protected override void Read()
    {
        var devices = Pc.Outputs ?? [];
        if (devices.SequenceEqual(listed)) return;
        listed = devices;
        Children.Clear();
        lines.Clear();
        lines.AddRange(devices.Select(LineOf));
        foreach (var line in lines) Children.Add(line);
        InvalidateMeasure();
        InvalidateVisual();
    }

    private InvokeBorder LineOf(AudioDevice device)
    {
        var p = Theme.P;
        var ink = device.Default ? p.Text : p.TextDim;
        var glyph = Theme.Glyph(PcGlyphs.Of(device), GlyphSize, ink);
        glyph.Margin = new Thickness(GlyphFrom, 0, 0, 0);
        glyph.HorizontalAlignment = HorizontalAlignment.Left;
        var name = Theme.T(device.Name, NameSize, ink);
        name.Margin = new Thickness(NameFrom, 0, GlyphFrom, 0);
        name.VerticalAlignment = VerticalAlignment.Center;
        var line = new InvokeBorder(() =>
        {
            if (!device.Default) Pc.ChooseDevice(device);
        })
        { Child = new Grid { Children = { glyph, name } }, CornerRadius = Radii.Row };
        AutomationProperties.SetName(line, device.Default ? $"{device.Name}, {PcWords.On}" : device.Name);
        line.TakePointer(plane: !device.Default);
        if (device.Default) line.Background = p.Selected;
        return line;
    }

    // ── what it says ────────────────────────────────────────────────────────────────────────────
    public bool Pressed => false;

    public bool Lit => false;

    public string Said => Part.Name;

    public (Panel Place, UIElement Over)? Digit => null;

    protected override bool Whole => false;

    // ── its place ───────────────────────────────────────────────────────────────────────────────
    protected override double Own(double width) => ListFrom;

    /// How many there is room for.
    private static int Fits(double high) => (int)((high - HomeGrid.Gap) / HomeGrid.Module);

    protected override void Lay(Size room)
    {
        int fit = Fits(room.Height);
        for (int i = 0; i < lines.Count; i++)
        {
            lines[i].Visibility = i < fit ? Visibility.Visible : Visibility.Hidden;
            lines[i].Measure(new Size(Math.Max(0, room.Width - 2 * PlaneIn), HomeGrid.Module));
        }
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        for (int i = 0; i < lines.Count; i++) lines[i].Arrange(new Rect(PlaneIn, HomeGrid.Gap + i * HomeGrid.Module, Math.Max(0, finalSize.Width - 2 * PlaneIn), HomeGrid.Module));
        return finalSize;
    }
}
