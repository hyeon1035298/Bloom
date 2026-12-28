using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A line its room cuts short with an ellipsis says the whole of itself in a card while the pointer is on it. In one place
/// for every window: a line that says something of its own there, or lies in something that does, is left as it is.
internal static class CutWords
{
    /// The card is this class's own: put on as the pointer comes, taken off once the line has room again.
    private static readonly DependencyProperty Ours = DependencyProperty.RegisterAttached("Ours", typeof(string), typeof(CutWords));

    private static bool follows;

    /// Once, before the first window is made.
    public static void Follow()
    {
        if (follows) return;
        follows = true;
        EventManager.RegisterClassHandler(typeof(TextBlock), UIElement.MouseEnterEvent, new MouseEventHandler((sender, _) => Look((TextBlock)sender)));
    }

    internal static void Look(TextBlock line)
    {
        // Reused lines can acquire their own tip or a parent's between visits.
        if (line.GetValue(Ours) is string previous)
        {
            if (ReferenceEquals(line.ToolTip, previous)) line.ClearValue(FrameworkElement.ToolTipProperty);
            line.ClearValue(Ours);
        }
        if (line.TextTrimming == TextTrimming.None || Told(line) || !IsCut(line)) return;
        line.ToolTip = line.Text;
        line.SetValue(Ours, line.Text);
    }

    /// Whether its one line is wider than its room, or its lines are more than it may take.
    public static bool IsCut(TextBlock line)
    {
        if (line.TextTrimming == TextTrimming.None || line.Text.Length == 0 || line.ActualWidth <= 0) return false;
        var whole = new FormattedText(line.Text, System.Globalization.CultureInfo.CurrentUICulture, line.FlowDirection,
            new Typeface(line.FontFamily, line.FontStyle, line.FontWeight, line.FontStretch), line.FontSize, Brushes.Black, null,
            TextOptions.GetTextFormattingMode(line), VisualTreeHelper.GetDpi(line).PixelsPerDip);
        double room = line.ActualWidth - line.Padding.Left - line.Padding.Right + 1;
        if (line.TextWrapping == TextWrapping.NoWrap) return room < whole.Width;
        whole.MaxTextWidth = room;
        if (line.LineHeight > 0) whole.LineHeight = line.LineHeight; // NaN: the font's own
        return line.ActualHeight - line.Padding.Top - line.Padding.Bottom + line.FontSize / 2 < whole.Height;
    }

    private static bool Told(DependencyObject line)
    {
        for (DependencyObject? at = line; at is Visual; at = VisualTreeHelper.GetParent(at))
            if (at is FrameworkElement { ToolTip: not null }) return true;
        return false;
    }
}
