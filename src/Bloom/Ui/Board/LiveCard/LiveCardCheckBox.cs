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

/// A live card's check box: Bloom's tick box with its label beside it (faint and struck through when on, as a done
/// checklist item reads). The whole row takes the press and keeps it from the board under it. Screen readers and UI
/// automation see a check box whose Toggle does what a press does.
internal sealed class LiveCardCheckBox : SmoothBorder
{
    /// The room after the box, and how far a label's first line is down for its middle to meet the box's.
    private const double BoxGap = 8, LabelDrop = 1;

    private readonly TickBox box = new(false) { VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, BoxGap, 0) };
    private readonly TextBlock label, about;
    private string labelText = "";

    public LiveCardCheckBox()
    {
        Padding = new Thickness(6, 4, 6, 4);
        Margin = new Thickness(-6, 0, -6, 0); // the row's hover fill reaches past the text, the box stays in line
        Role = () => Radii.Row;
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;

        label = Theme.T("", LiveCardControls.BodySize, Theme.P.Text, Theme.Regular, false);
        label.TextWrapping = TextWrapping.Wrap;
        label.VerticalAlignment = VerticalAlignment.Top;
        label.Margin = new Thickness(0, LabelDrop, 0, 0);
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

        ButtonPress.On(this, over => Background = over ? Theme.P.Hover : Brushes.Transparent).Click = Toggle;
        TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2));
        TutorialParts.Keys(this, Toggle);
    }

    /// The user turned it on or off (the new value).
    public event Action<bool>? Toggled;

    public bool IsOn => box.On;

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
        if (box.On == value) return;
        box.On = value;
        label.Foreground = value ? Theme.P.TextFaint : Theme.P.Text;
        label.TextDecorations = value ? TextDecorations.Strikethrough : null;
    }

    /// A press: turned over and told.
    public void Toggle()
    {
        if (!IsEnabled) return;
        Show(!box.On);
        Toggled?.Invoke(box.On);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(LiveCardCheckBox owner) : FrameworkElementAutomationPeer(owner), IToggleProvider
    {
        public ToggleState ToggleState => owner.IsOn ? ToggleState.On : ToggleState.Off;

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
