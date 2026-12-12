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
internal sealed class LiveCardCheckBox : SmoothBorder
{
    private const double BoxSide = 15, TickSide = 11, BoxRadius = 4, BoxLine = 1.5;

    /// The tick in a 24 by 24 box: a short stroke down and a long one up, as one filled shape.
    private static readonly Geometry TickShape = Frozen(Geometry.Parse("F1 M3.5 12.5 L5.5 10.5 L9.5 14.5 L18.5 5.5 L20.5 7.5 L9.5 18.5 Z"));

    private readonly SmoothBorder box;
    private readonly FrameworkElement tick;
    private readonly TextBlock label, about;
    private string labelText = "";
    private bool on;

    public LiveCardCheckBox()
    {
        Padding = new Thickness(6, 4, 6, 4);
        Margin = new Thickness(-6, 0, -6, 0); // the row's hover fill reaches past the text, the box stays in line
        CornerRadius = Radii.Row(6);
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;

        tick = LiveCardControls.IconBox(TickShape, TickSide, Theme.P.AccentInk);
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
        label = Theme.T("", LiveCardControls.BodySize, Theme.P.Text, Theme.Regular, false);
        label.TextWrapping = TextWrapping.Wrap;
        label.VerticalAlignment = VerticalAlignment.Top;
        about = Theme.T("", LiveCardControls.CaptionSize, Theme.P.TextDim, Theme.Regular, false);
        about.TextWrapping = TextWrapping.Wrap;
        about.Margin = new Thickness(0, 2, 0, 0);
        about.Visibility = Visibility.Collapsed;
        var words = new StackPanel();
        words.Children.Add(label);
        words.Children.Add(about);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(box);
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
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

    /// A smaller line under the label (none when empty).
    public string Description
    {
        get => about.Text;
        set
        {
            about.Text = Hangul.KeepAll(value);
            about.Visibility = value.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        }
    }

    /// Shows `value` as the state holds it; tells no one.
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

    private static Geometry Frozen(Geometry geometry)
    {
        geometry.Freeze();
        return geometry;
    }

    private void Paint()
    {
        box.Background = on ? Theme.P.Accent : Brushes.Transparent;
        box.BorderBrush = on ? Theme.P.Accent : Theme.P.EdgeStrong;
        tick.Visibility = on ? Visibility.Visible : Visibility.Hidden;
        label.Foreground = on ? Theme.P.TextFaint : Theme.P.Text;
        label.TextDecorations = on ? TextDecorations.Strikethrough : null;
    }

    private sealed class Peer(LiveCardCheckBox owner) : FrameworkElementAutomationPeer(owner), IToggleProvider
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
