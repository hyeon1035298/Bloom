using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui.Board;

/// Where a message is written at the foot of the chat column: one field with what goes along over the words (`above`) and
/// the chat window's send key at its end. A press anywhere on the field puts the caret in the box.
internal sealed class BoardChatComposer : SmoothBorder
{
    private const double WordSize = TextSize.Row, MostTall = 110;

    private readonly TextBlock hint;
    private readonly SendKey key;
    private readonly InvokeBorder send;

    /// `beside`: buttons between the words and the send button.
    public BoardChatComposer(string placeholder, int maxLength, Action sendOrStop, UIElement? above = null, params UIElement[] beside)
    {
        Role = () => Radii.Field;
        Background = Theme.P.SegWell;
        Margin = new Thickness(12, 0, 12, 12);
        Padding = new Thickness(10);
        BorderThickness = new Thickness(1.5);
        Cursor = Cursors.IBeam;

        Box = BoardPanelKit.TextInput("", true);
        Box.FontSize = WordSize;
        Box.MaxHeight = MostTall;
        Box.MaxLength = maxLength;
        Box.IsKeyboardFocusedChanged += (_, _) => BorderBrush = Box.IsKeyboardFocused ? Theme.P.TextDim : null;
        AutomationProperties.SetName(Box, placeholder);
        hint = Theme.T(placeholder, WordSize, Theme.P.TextFaint);
        hint.IsHitTestVisible = false;
        Box.TextChanged += (_, _) => Sync();
        var words = new Grid { Margin = new Thickness(6, 6, 0, 6), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(hint);
        words.Children.Add(Box);

        // The board also takes Tab and a screen reader's Invoke. Keep one hit target for all three ways of pressing it.
        key = new SendKey();
        send = new InvokeBorder(sendOrStop)
        {
            Child = key,
            Role = () => Radii.Control(SendKey.Side),
            Background = Brushes.Transparent,
            Margin = new Thickness(8, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Bottom,
        };
        send.TakePointer();
        send.TakeKeyboard();

        var row = new DockPanel();
        DockPanel.SetDock(send, Dock.Right);
        row.Children.Add(send);
        foreach (var button in beside)
        {
            DockPanel.SetDock(button, Dock.Right);
            row.Children.Add(button);
        }
        row.Children.Add(words);
        var column = new StackPanel();
        if (above is not null) column.Children.Add(above);
        column.Children.Add(row);
        Child = column;

        MouseLeftButtonDown += (_, e) =>
        {
            if (Box.IsKeyboardFocusWithin || e.OriginalSource is DependencyObject from && send.IsAncestorOf(from)) return;
            Box.Focus();
            Keyboard.Focus(Box);
        };
        SetStops(false);
    }

    public TextBox Box { get; }

    /// Whether the button stops what is running instead of sending.
    public void SetStops(bool on)
    {
        key.Stops = on;
        string name = on ? Tr("답변 중지", "Stop generating") : Tr("전송", "Send");
        send.ToolTip = on ? Tr("답변 중지 (Ctrl+.)", "Stop generating (Ctrl+.)") : name;
        AutomationProperties.SetName(send, name);
        Sync();
    }

    private void Sync()
    {
        hint.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        BoardPanelKit.SetEnabled(send, key.Stops || !string.IsNullOrWhiteSpace(Box.Text));
    }
}
