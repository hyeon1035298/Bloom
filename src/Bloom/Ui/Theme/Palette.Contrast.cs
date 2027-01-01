using System;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

internal sealed partial class Palette
{
    /// The accent where it is a sign in its own right, and the ink on one. The chosen colour itself stays
    /// as it was picked, including in the colour picker's samples.
    public readonly SolidColorBrush Mark = new(), MarkInk = new();

    private (Color text, Color dim, Color faint, Color frame, Color ok, Color warn, Color danger) plain;
    private Color hardest;
    private Color accentWords;

    /// The window behind that gives the words the least contrast: white in the dark theme, black in the light.
    /// Start from the style's inks each time so sliding the transparency back restores exactly what was there.
    private void ReadOver(GlassLook look)
    {
        var glass = GlassAt(look);
        var card = Layered.Over(glass, Card.Color);
        var tile = Layered.Over(card, Tile.Color);
        // the faint words are on cards and what lies on them, but not on the plane of what is chosen (SelectedTone)
        hardest = Harder(card, tile);
        if (FaintOnGlass) hardest = Harder(hardest, glass);
        TextFaint.Color = Readable(plain.faint, 4.5);
        hardest = Harder(Harder(glass, Solid.Color), Harder(Layered.Over(card, Selected.Color), tile));
        Text.Color = Readable(plain.text, 4.5);
        TextDim.Color = Readable(plain.dim, 4.5);
        TextOnFrame.Color = Readable(plain.frame, 4.5);
        Ok.Color = Readable(plain.ok, 4.5);
        Warn.Color = Readable(plain.warn, 4.5);
        Danger.Color = Readable(plain.danger, 4.5);
        PaintMark();

        Color Harder(Color a, Color b) => (Accents.Luminance(a) > Accents.Luminance(b)) == Dark ? a : b;
    }

    /// What the glass comes to over that window.
    private Color GlassAt(GlassLook look)
    {
        byte held = (byte)Math.Round(255 * (Dark ? look.Frost.White : look.Frost.Black));
        var frost = Color.FromArgb((byte)Math.Round(255 * look.Haze), held, held, held);
        return Layered.Over(Layered.Over(Dark ? Colors.White : Colors.Black, frost), look.Tint);
    }

    private void PaintMark()
    {
        Mark.Color = ReadableAccent(Accents.MinContrast);
        MarkInk.Color = InkOn(Mark.Color, Dark);
        AccentText.Color = Readable(accentWords, 4.5);
    }

    /// The accent as it is, else the main button's shade of it, else that one lighter or deeper in its own hue: a switch
    /// and the button beside it stay one colour, where the theme's ink would turn the switch gray.
    private Color ReadableAccent(double least)
    {
        if (Reads(Accent.Color, least)) return Accent.Color;
        const double step = 0.01;
        var (h, s, l) = Hsl.From(Main.Color);
        for (var c = Main.Color; l is > 0 and < 1; c = Hsl.To(0xFF, h, s, l = Math.Clamp(l + (Dark ? step : -step), 0, 1)))
            if (Reads(c, least)) return c;
        return Readable(Accent.Color, least);
    }

    /// Whether it reaches the ratio over the ground that gives the least contrast.
    private bool Reads(Color c, double least)
    {
        double ground = Accents.Luminance(hardest), light = Accents.Luminance(c);
        return Dark ? light + 0.05 >= least * (ground + 0.05) : ground + 0.05 >= least * (light + 0.05);
    }

    /// The least of the theme's lightest or deepest ink it takes to reach the ratio, in steps of 1/255.
    private Color Readable(Color ink, double least)
    {
        if (Reads(ink, least)) return ink;
        Color end = Dark ? OffWhite : Color.FromRgb(0x18, 0x18, 0x1B);
        int lo = 0, hi = 255;
        while (lo + 1 < hi)
        {
            int mid = (lo + hi) / 2;
            if (Reads(Layered.Over(ink, end with { A = (byte)mid }), least)) hi = mid;
            else lo = mid;
        }
        return Layered.Over(ink, end with { A = (byte)hi });
    }

    public bool ContrastTheme { get; private set; }

    /// Keep the shared brushes, but follow the user's Windows colours. No tint or transparency over them.
    private void SystemContrast() => SystemContrast(SystemColors.WindowColor, SystemColors.WindowTextColor, SystemColors.HighlightColor, SystemColors.HighlightTextColor);

    internal void SystemContrast(Color paper, Color ink, Color lit, Color on)
    {
        ContrastTheme = true;
        foreach (var b in new[] { Solid, Card, Raised, Lifted, Pane, Lead, LeadPane, PaneOver, PaneOn, Hover, Selected, Tile, TileOn, TileOnHover,
            Key, TileKey, Btn, BtnHover, Chip, SegWell, SegWellOn, Well, Code, CodeWell, Popup, Dock, Menu, Drawer, Off })
            b.Color = paper;
        foreach (var b in new[] { Text, TextDim, TextFaint, TextOnFrame, TileFg, TileOff, KeyFg, Knob, Edge, EdgeStrong, Rule, Line,
            CardLine, LeadLine, PopupLine, DockLine, Thumb, Bar, BarDay, Track, Ok, Warn, Danger, DockDot, AccentText })
            b.Color = ink;
        foreach (var b in new[] { Accent, Main, On, DangerFill, Selection, AccentKey }) b.Color = lit;
        foreach (var b in new[] { AccentInk, MainInk, OnFg, DangerInk }) b.Color = on;
        Mark.Color = Accents.Contrast(lit, paper) >= Accents.MinContrast ? lit : ink;
        MarkInk.Color = Mark.Color == lit ? on : paper;
        AccentSoft.Color = SegOn.Color = paper;
        Desk.SystemContrast(Mark.Color, MarkInk.Color);
    }
}
