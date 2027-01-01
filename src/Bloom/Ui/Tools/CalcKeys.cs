using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;

namespace Bloom.Ui;

/// The calculator's keys, four by four: figures on a quiet ground, signs a step up from it and = as the main step. They
/// write into the line above them. Tab stops at them once and the arrows go from key to key.
internal sealed class CalcKeys : UniformGrid
{
    private const double Gap = 2, WordSize = 16;
    private const string Equal = "=";

    private static readonly string[] Order = ["7", "8", "9", "÷", "4", "5", "6", "×", "1", "2", "3", "−", "0", ".", Equal, "+"];

    public CalcKeys(Action<string> write, Action equal, string equalTip)
    {
        Rows = Columns = 4;
        Margin = new Thickness(-Gap / 2);
        KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Once);
        KeyboardNavigation.SetDirectionalNavigation(this, KeyboardNavigationMode.Contained);
        foreach (string key in Order) Children.Add(Key(key, key == Equal ? equal : () => write(key), key == Equal ? equalTip : null));
    }

    /// Whether a key joins what is before it to what comes next.
    public static bool Joins(string key) => key is "÷" or "×" or "−" or "+";

    private static InvokeBorder Key(string key, Action press, string? tip)
    {
        bool main = key == Equal;
        var word = Theme.Label(key, WordSize, main ? Theme.P.MainInk : Theme.P.Text, Theme.Medium, inBorder: true);
        word.HorizontalAlignment = HorizontalAlignment.Center;
        var b = new InvokeBorder(press) { Child = word, Role = () => Radii.Control(32), Margin = new Thickness(Gap / 2), ToolTip = tip };
        AutomationProperties.SetName(b, key);
        if (main) ButtonLook.Primary(b, Theme.P);
        else if (Joins(key)) ButtonLook.OnPlane(b);
        else ButtonLook.Quiet(b);
        b.TakePointer();
        b.TakeKeyboard();
        return b;
    }
}
