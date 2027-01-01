using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;

namespace Bloom.Ui.Board;

/// What the lines of the board's two conversations are drawn with. Only what this PC's user wrote stands on a plane of
/// its own at the right; everyone else's words are plain, under who said them.
internal static class BoardChatLook
{
    public const double WordSize = TextSize.Row, LineTall = 22;

    /// The avatar and the room after it: where a person's words start.
    public const double PersonIndent = BoardAvatar.Size + 10;

    private const double NameSize = 13, TimeSize = TextSize.Aside;

    public static TextBlock Words(string text) => new()
    {
        Text = text,
        FontFamily = Theme.Sans,
        FontSize = WordSize,
        LineHeight = LineTall,
        LineStackingStrategy = LineStackingStrategy.BlockLineHeight,
        Foreground = Theme.P.Text,
        TextWrapping = TextWrapping.Wrap,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    /// The user's own words on the plane a question has in the chat window, at most `widest` wide.
    public static SmoothBorder Mine(UIElement content, double widest) => new()
    {
        Child = content,
        Background = Theme.P.Selected,
        Role = () => WideAnswer.QuestionCorners,
        Padding = new Thickness(14, 7, 14, 7),
        MaxWidth = widest,
        HorizontalAlignment = HorizontalAlignment.Right,
    };

    /// Words with nothing behind them, taking the pointer across their whole box.
    public static Border Plain(UIElement content) => new() { Child = content, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left };

    /// The plane a live card lies on in the conversation.
    public static SmoothBorder Card(UIElement content, double width) => new()
    {
        Role = () => Radii.Menu,
        Child = content,
        Background = Theme.P.Card,
        BorderBrush = Theme.P.CardLine,
        BorderThickness = new Thickness(1),
        Padding = new Thickness(14, 0, 14, 12),
        Width = width,
        HorizontalAlignment = HorizontalAlignment.Left,
    };

    /// A live card's title with a word on what it is at its end.
    public static DockPanel CardTitle(TextBlock title, UIElement tag)
    {
        const double Tall = 38;
        DockPanel.SetDock(tag, Dock.Right);
        var row = new DockPanel { Height = Tall, Background = Brushes.Transparent };
        row.Children.Add(tag);
        row.Children.Add(title);
        return row;
    }

    public static TextBlock CardName(string title)
    {
        var name = Theme.T(title, 14, Theme.P.Text, Theme.Semi);
        name.Margin = new Thickness(0, 0, 8, 0);
        return name;
    }

    /// In Bloom's language: the PC's would put 오후 on an English screen of a Korean Windows.
    public static string Clock(DateTime when) => when.ToString("t", Culture);

    public static TextBlock Day(DateTime when)
    {
        DateTime today = DateTime.Now.Date;
        string label = when.Date == today ? Tr("오늘", "Today")
            : when.Date == today.AddDays(-1) ? Tr("어제", "Yesterday")
            : when.ToString("M", Culture);
        var row = Theme.T(label, TimeSize, Theme.P.TextFaint, ellipsis: false);
        row.HorizontalAlignment = HorizontalAlignment.Center;
        row.Margin = new Thickness(0, 14, 0, 0);
        return row;
    }

    /// A short status beside its mark, with the accent on the dot alone.
    public static StackPanel Status(string label, FrameworkElement? mark = null)
    {
        mark ??= new Ellipse { Width = 6, Height = 6, Fill = Theme.P.Accent };
        mark.Margin = new Thickness(0, 0, 6, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        var row = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        row.Children.Add(mark);
        row.Children.Add(Theme.T(label, TimeSize, Theme.P.TextFaint, ellipsis: false));
        return row;
    }

    /// Over the first message that came while the conversation was not looked at.
    public static StackPanel NewMark(int count)
    {
        var row = Status(count == 1 ? Tr("새 메시지 1개", "1 new message") : Tr($"새 메시지 {count}개", $"{count} new messages"));
        row.HorizontalAlignment = HorizontalAlignment.Center;
        row.Margin = new Thickness(0, 14, 0, 0);
        return row;
    }

    /// The AI's mark and name over what it wrote; when, in the tooltip.
    public static StackPanel AiName(DateTime when)
    {
        var mark = Theme.Sparkle(13, Theme.P.TextDim);
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, 7, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 3), Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = Clock(when) };
        row.Children.Add(mark);
        row.Children.Add(Theme.T("AI", NameSize, Theme.P.TextDim, ellipsis: false));
        return row;
    }

    /// Who wrote the lines under it and when; what they may do on the board, in the tooltip.
    public static StackPanel PersonName(string nick, string role, DateTime when)
    {
        var name = Theme.T(nick, NameSize, Theme.P.Text, Theme.Semi);
        name.MaxWidth = 150;
        var time = Theme.T(Clock(when), TimeSize, Theme.P.TextFaint, ellipsis: false);
        time.Margin = new Thickness(7, 0, 0, 0);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left, ToolTip = nick + ", " + role };
        row.Children.Add(name);
        row.Children.Add(time);
        return row;
    }

    /// Something that happened, on one line under the conversation's words: an icon, what it was, and what can be done
    /// about it (one thing at the line's end, more on a line of their own).
    public static StackPanel Notice(char glyph, string text, IReadOnlyList<FrameworkElement> actions)
    {
        const double IconGap = 8, IconSize = 13;
        var icon = Theme.Glyph(glyph, IconSize, Theme.P.TextDim);
        icon.Margin = new Thickness(0, 3, IconGap, 0);
        icon.VerticalAlignment = VerticalAlignment.Top;
        DockPanel.SetDock(icon, Dock.Left);
        var line = new DockPanel();
        line.Children.Add(icon);
        if (actions.Count == 1)
        {
            actions[0].Margin = new Thickness(10, 0, 0, 0);
            actions[0].VerticalAlignment = VerticalAlignment.Top;
            DockPanel.SetDock(actions[0], Dock.Right);
            line.Children.Add(actions[0]);
        }
        line.Children.Add(BoardPanelKit.Wrapped(text, NameSize, Theme.P.TextDim, keepWords: true));
        var body = new StackPanel();
        body.Children.Add(line);
        if (actions.Count > 1)
        {
            var row = new WrapPanel { Margin = new Thickness(IconSize + IconGap, 4, 0, 0) };
            foreach (var action in actions)
            {
                action.Margin = new Thickness(0, 0, 16, 0);
                row.Children.Add(action);
            }
            body.Children.Add(row);
        }
        return body;
    }

    /// Words that press, for a notice. `name`: what it does in full, for its tooltip and a screen reader.
    public static SmoothBorder Link(string label, string name, Action press)
    {
        var words = Theme.T(label, NameSize, Theme.P.Text, Theme.Semi, false);
        var link = new InvokeBorder(press) { Child = words, Background = Brushes.Transparent, Role = () => Radii.Key, ToolTip = name == label ? null : name };
        AutomationProperties.SetName(link, name);
        link.TakePointer();
        link.TakeKeyboard();
        link.MouseEnter += (_, _) => words.TextDecorations = TextDecorations.Underline;
        link.MouseLeave += (_, _) => words.TextDecorations = null;
        return link;
    }

    /// Bloom's own words in the middle of the conversation.
    public static TextBlock Aside(string text)
    {
        var words = BoardPanelKit.Wrapped(text, NameSize, Theme.P.TextDim, keepWords: true);
        words.TextAlignment = TextAlignment.Center;
        words.HorizontalAlignment = HorizontalAlignment.Center;
        return words;
    }
}
