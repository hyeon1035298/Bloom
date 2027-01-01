using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Bloom.Ui;

/// What a slider that draws itself is to screen readers and UI automation: a Slider from `min` to `max`, named by
/// AutomationProperties.Name for what it sets, its value in the words shown for it (`words`). `set` moves it as a hand
/// does and lets it go.
internal sealed class SliderPeer(FrameworkElement owner, int min, int max, Func<int> value, Func<string> words, Action<int> set, Func<(int low, int high)>? limits = null) : FrameworkElementAutomationPeer(owner), IRangeValueProvider, IValueProvider
{
    private int last = value();
    private string said = words();

    /// A second handle can narrow the range as it moves.
    private (int low, int high) bounds = limits?.Invoke() ?? (min, max);

    /// Keep the number and the displayed words together. A change without a reader needs no peer or formatted value.
    public static void Changed(FrameworkElement slider)
    {
        if (UIElementAutomationPeer.FromElement(slider) is SliderPeer peer) peer.Report();
    }

    private void Report()
    {
        if (limits?.Invoke() is { } range && range != bounds)
        {
            var beforeRange = bounds;
            bounds = range;
            if (ListenerExists(AutomationEvents.PropertyChanged))
            {
                if (range.low != beforeRange.low) RaisePropertyChangedEvent(RangeValuePatternIdentifiers.MinimumProperty, (double)beforeRange.low, (double)range.low);
                if (range.high != beforeRange.high) RaisePropertyChangedEvent(RangeValuePatternIdentifiers.MaximumProperty, (double)beforeRange.high, (double)range.high);
            }
        }
        int next = value();
        if (next == last) return;
        string label = words();
        int old = last;
        string before = said;
        (last, said) = (next, label);
        if (!ListenerExists(AutomationEvents.PropertyChanged)) return;
        RaisePropertyChangedEvent(RangeValuePatternIdentifiers.ValueProperty, (double)old, (double)next);
        if (label != before) RaisePropertyChangedEvent(ValuePatternIdentifiers.ValueProperty, before, label);
    }

    protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Slider;

    protected override string GetClassNameCore() => "Slider";

    // what it is made of says nothing of its own
    protected override List<AutomationPeer>? GetChildrenCore() => null;

    public override object? GetPattern(PatternInterface pattern) => pattern is PatternInterface.RangeValue or PatternInterface.Value ? this : base.GetPattern(pattern);

    public bool IsReadOnly => !Owner.IsEnabled;

    public double Value => value();

    public double Minimum => limits?.Invoke().low ?? min;

    public double Maximum => limits?.Invoke().high ?? max;

    public double SmallChange => 1;

    public double LargeChange => Math.Max(1, (max - min) / 10);

    string IValueProvider.Value => words();

    public void SetValue(double to)
    {
        if (IsReadOnly) throw new ElementNotEnabledException();
        if (!double.IsFinite(to)) throw new ArgumentOutOfRangeException(nameof(to));
        int next = (int)Math.Round(Math.Clamp(to, Minimum, Maximum));
        if (next != value()) set(next);
    }

    public void SetValue(string to)
    {
        if (!double.TryParse(to, NumberStyles.Float, CultureInfo.InvariantCulture, out double number)) throw new ArgumentException("not a number", nameof(to));
        SetValue(number);
    }
}
