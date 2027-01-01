using System;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A key with one symbol on a ground of its own (PlayerInk): bare until the pointer comes, on a plate at rest too, or lit
/// while what it turns on is on. As large as its place.
internal sealed class GlyphKey : InvokeBorder
{
    /// What a key is dimmed to while it cannot be pressed.
    public const double Faded = 0.35;

    private readonly Palette look;
    private readonly bool seated;
    private readonly TextBlock glyph;
    private bool over;

    /// `seated`: it has a plate at rest.
    public GlyphKey(char glyph, string tip, Action click, Palette look, double size = 16, bool seated = false) : base(click)
    {
        (this.look, this.seated) = (look, seated);
        Child = this.glyph = Theme.Glyph(glyph, size, look.TextDim);
        ToolTip = tip;
        Cursor = Cursors.Hand;
        Radii.Fit(this);
        ButtonPress.On(this, on =>
        {
            over = on;
            Paint();
        }, look: look).Click = click;
        TakeKeyboard();
        IsEnabledChanged += (_, _) => Opacity = IsEnabled ? 1 : Faded;
        Paint();
    }

    public char Sign
    {
        set => glyph.Text = value.ToString();
    }

    public double Size
    {
        set => glyph.FontSize = value;
    }

    /// What it turns on is on.
    public bool Lit
    {
        get;
        set
        {
            if (value == field) return;
            field = value;
            Paint();
        }
    }

    /// It lies on a plate already, so its own is a step further from it.
    public bool OnPlate { get; init; }

    public override void Restyle()
    {
        base.Restyle();
        Paint();
    }

    private void Paint()
    {
        if (look.ContrastTheme && Lit) // its plates have the ground's colour there
        {
            (Background, glyph.Foreground) = (look.Main, look.MainInk);
            return;
        }
        Background = over || (Lit && OnPlate) ? look.BtnHover : Lit || seated ? look.Btn : Brushes.Transparent;
        glyph.Foreground = Lit || seated ? look.Text : look.TextDim;
    }
}
