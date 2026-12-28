using System.Windows;
using System.Windows.Media;

namespace Bloom.Ui;

/// A side row that keeps a place open. Its words keep their weight so they do not move as the choice moves.
internal abstract class StudioChoice : StudioButton
{
    private bool on;

    protected StudioChoice()
    {
        Role = () => Radii.Row;
        Background = Brushes.Transparent;
        ButtonPress.On(this, Light);
        IsOn = () => On;
    }

    public bool On
    {
        get => on;
        set
        {
            if (on == value) return;
            on = value;
            Light(IsMouseOver);
            SelectedTone.Set(this, value);
            Toggled(this, value);
        }
    }

    private void Light(bool over) => Background = on ? Theme.P.Selected : over ? Theme.P.Hover : Brushes.Transparent;

    public override void Restyle()
    {
        base.Restyle();
        if (on) SelectedTone.Again(this);
    }
}
