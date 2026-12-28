using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;

namespace Bloom.Ui;

/// A studio control can bind its action once its parts exist. A pointer press does not take focus,
/// so it hands over a field just as leaving it by Tab does.
internal class StudioButton : InvokeBorder
{
    private sealed class Press
    {
        public Action? Click { get; set; }

        public void Run()
        {
            StudioLook.HandOver(Keyboard.FocusedElement as FrameworkElement);
            Click?.Invoke();
        }
    }

    private readonly Press press;

    public StudioButton() : this(new Press()) { }

    private StudioButton(Press press) : base(press.Run) => this.press = press;

    public void Bind(Action click, string? name = null)
    {
        press.Click = click;
        if (name is not null) AutomationProperties.SetName(this, name);
        TakePointer();
        TakeKeyboard();
    }
}
