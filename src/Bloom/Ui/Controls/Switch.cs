using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// On/off switch (settings): a track, faint off and the accent on, with a knob riding from end to end, light off and in
/// the accent's own ink on (its measures: StyleForm.Switch). Both colours switch together to keep their contrast.
internal sealed class Switch : SmoothBorder
{
    private readonly SmoothBorder knob = new() { Role = () => new CornerRadius(Form.KnobCorner) };
    private readonly TranslateTransform shift = new();
    private readonly MotionTrack glide = new();
    private bool on;
    private Action? press;

    /// Only a working switch needs a peer. A switch drawn on a button or in a preview is part of its host.
    public void Bind(string name, Action toggle)
    {
        press = toggle;
        AutomationProperties.SetName(this, name);
    }

    protected override AutomationPeer? OnCreateAutomationPeer() =>
        press is null ? base.OnCreateAutomationPeer() : new InvokeBorder.Peer(this, press, () => On);

    private static StyleSwitch Form => StyleForm.Now.Switch;

    /// Its width in the style shown (a line with no switch keeps this much room to line up with one that has, OrderControls).
    public static double Wide => Form.Wide;

    public Switch(bool value)
    {
        Role = () => new CornerRadius(Form.Corner);
        knob.RenderTransform = shift;
        Child = new Canvas { Children = { knob } };
        VerticalAlignment = VerticalAlignment.Center;
        on = value;
        Restyle();
    }

    /// The style changed while it is shown: drawn again in the new one, where it is now.
    public override void Restyle()
    {
        base.Restyle();
        knob.Restyle();
        var form = Form;
        (Width, Height) = (form.Wide, form.Tall);
        (knob.Width, knob.Height) = (form.KnobWide, form.KnobTall);
        Canvas.SetTop(knob, form.Inset);
        Paint();
        Place(false);
    }

    public bool On
    {
        get => on;
        set
        {
            bool changed = value != on;
            if (!changed) return;
            on = value;
            Paint();
            Place(IsLoaded && Motion.ByPointer && Motion.Moves);
            if (press is not null) InvokeBorder.Toggled(this, value);
        }
    }

    private void Paint()
    {
        var p = Theme.P;
        Background = on ? p.Mark : p.Off;
        knob.Background = on ? p.MarkInk : p.Knob;
    }

    /// Lay out at the new end once. A second press turns the knob round at its current position and speed.
    private void Place(bool animate)
    {
        var form = Form;
        double from = Canvas.GetLeft(knob) + shift.X, to = on ? form.Wide - form.KnobWide - form.Inset : form.Inset;
        Canvas.SetLeft(knob, to);
        if (animate) glide.MoveFrom(knob, shift, new Vector(from - to, 0), Motion.Quick);
        else
        {
            glide.Stop();
            shift.X = 0;
        }
    }
}
