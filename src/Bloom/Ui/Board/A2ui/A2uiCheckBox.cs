using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui.Board;

/// A live card's check box: a small box that fills with the accent and shows a tick when on, its label beside it
/// (faint and struck through when on, as a done checklist item reads). The whole row takes the press and keeps it from
/// the board under it. Screen readers and UI automation see a check box whose Toggle does what a press does.
internal sealed class A2uiCheckBox : SmoothBorder
{
    private const double BoxSide = 15, TickSide = 11, BoxRadius = 4, BoxLine = 1.5;

    private readonly SmoothBorder box;
    private readonly FrameworkElement tick;
    private readonly TextBlock label;
    private string labelText = "";
    private bool on;

    /// `tickShape`: the tick in a 24 by 24 box (the icon table's "check").
    public A2uiCheckBox(Geometry? tickShape)
    {
        Padding = new Thickness(6, 4, 6, 4);
        Margin = new Thickness(-6, 0, -6, 0); // the row's hover fill reaches past the text, the box stays in line
        CornerRadius = Radii.Row(6);
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;

        tick = A2uiControls.IconBox(tickShape, TickSide, Theme.P.AccentInk);
        box = new SmoothBorder
        {
            Width = BoxSide,
            Height = BoxSide,
            CornerRadius = new CornerRadius(BoxRadius),
            BorderThickness = new Thickness(BoxLine),
            VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(0, 2, 8, 0),
            Child = tick,
        };
        label = Theme.T("", A2uiControls.BodySize, Theme.P.Text, Theme.Regular, false);
        label.TextWrapping = TextWrapping.Wrap;
        label.VerticalAlignment = VerticalAlignment.Top;

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(box);
        Grid.SetColumn(label, 1);
        row.Children.Add(label);
        Child = row;

        MouseEnter += (_, _) => Background = Theme.P.Hover;
        MouseLeave += (_, _) => Background = Brushes.Transparent;
        MouseLeftButtonDown += (_, e) => e.Handled = true;
        MouseLeftButtonUp += (_, e) =>
        {
            Toggle();
            e.Handled = true;
        };
        Paint();
    }

    /// The user turned it on or off (the new value).
    public event Action<bool>? Toggled;

    public bool IsOn => on;

    /// The words as given; drawn with Korean words kept whole when the line wraps.
    public string Label
    {
        get => labelText;
        set
        {
            labelText = value;
            label.Text = Hangul.KeepAll(value);
        }
    }

    /// Shows `value` as the data model holds it; tells no one.
    public void Show(bool value)
    {
        if (on == value) return;
        on = value;
        Paint();
    }

    /// A press: turned over and told.
    public void Toggle()
    {
        if (!IsEnabled) return;
        on = !on;
        Paint();
        Toggled?.Invoke(on);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private void Paint()
    {
        box.Background = on ? Theme.P.Accent : Brushes.Transparent;
        box.BorderBrush = on ? Theme.P.Accent : Theme.P.EdgeStrong;
        tick.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        label.Foreground = on ? Theme.P.TextFaint : Theme.P.Text;
        label.TextDecorations = on ? TextDecorations.Strikethrough : null;
    }

    private sealed class Peer(A2uiCheckBox owner) : FrameworkElementAutomationPeer(owner), IToggleProvider
    {
        public ToggleState ToggleState => owner.on ? ToggleState.On : ToggleState.Off;

        public void Toggle()
        {
            if (!owner.IsEnabled) throw new ElementNotEnabledException();
            owner.Dispatcher.BeginInvoke(owner.Toggle); // after UI Automation's call returns, as a press's work runs
        }

        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Toggle ? this : base.GetPattern(pattern);

        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.CheckBox;

        protected override string GetClassNameCore() => "CheckBox";

        protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : owner.Label;
    }
}
