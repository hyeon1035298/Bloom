using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Media;

namespace Bloom.Ui;

/// A switch that is pressed by itself on a row that does something else, or nothing. A press just beside it turns it too,
/// and it takes no more room than the switch.
internal sealed class SwitchKey : InvokeBorder
{
    /// How far round the switch a press still turns it.
    public const double Past = 8;

    private readonly Switch shown;

    /// `turn` gets what it is asked to be. It shows that once it is told so (Show).
    public SwitchKey(Action<bool> turn) : this(new Switch(false), turn)
    {
    }

    private SwitchKey(Switch shown, Action<bool> turn) : base(() => turn(!shown.On))
    {
        this.shown = shown;
        IsOn = () => shown.On;
        Child = shown;
        Padding = new Thickness(Past);
        Margin = Room(0, 0);
        Background = Brushes.Transparent;
        Role = () => new CornerRadius(StyleForm.Now.Switch.Corner); // the focus ring's, round the switch
        TakePointer();
    }

    /// The margin that leaves `before` and `after` free beside the switch as it is seen.
    public static Thickness Room(double before, double after) => new(before - Past, -Past, after - Past, -Past);

    /// `name`: what it turns.
    public void Show(string name, bool on)
    {
        bool changed = shown.On != on;
        shown.On = on;
        AutomationProperties.SetName(this, $"{name}, {(on ? Tr("끄기", "Turn off") : Tr("켜기", "Turn On"))}");
        if (changed) Toggled(this, on);
    }
}
