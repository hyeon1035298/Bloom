using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The chat column's head: AI | 팀원, how the conversation shown stands (the AI at work, a dot with a word, or the people
/// here), 더보기 and close.
internal sealed class BoardChatHead : Grid
{
    private const double Lead = 16, End = 8, WordSize = TextSize.Aside, Dot = 6;
    private const string AiKey = "ai", TeamKey = "team";

    /// The ⋯ of the icon font.
    private const char MoreGlyph = '\uE712';

    private readonly BoardWordSwitch words;
    private readonly Border stand = new() { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 4, 0), Background = Brushes.Transparent };
    private readonly SmoothBorder more, shut;
    private FrameworkElement? working;

    public BoardChatHead(BoardChatTab tab, Action<BoardChatTab> pick, Action<FrameworkElement> openMore, Action close)
    {
        Height = BoardHeaderBar.BarHeight;
        Margin = new Thickness(Lead, 0, End, 0);
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        words = new BoardWordSwitch([(AiKey, "AI"), (TeamKey, Tr("팀원", "Team"))], KeyOf(tab));
        words.Picked += key => pick(key == TeamKey ? BoardChatTab.Team : BoardChatTab.Ai);
        Children.Add(words);

        AutomationProperties.SetLiveSetting(stand, AutomationLiveSetting.Polite);
        SetColumn(stand, 1);
        Children.Add(stand);

        more = BoardPanelKit.IconButton(MoreGlyph, Tr("더보기", "More"), () => openMore(more!));
        SetColumn(more, 2);
        Children.Add(more);
        shut = BoardPanelKit.IconButton(G.Close, Tr("닫기", "Close"), close, glyphSize: 11);
        SetColumn(shut, 3);
        Children.Add(shut);
    }

    public void Set(BoardChatTab tab) => words.Set(KeyOf(tab));

    /// 더보기 stands only while it holds something; its place stays.
    public void ShowMore(bool on) => more.Visibility = on ? Visibility.Visible : Visibility.Hidden;

    /// How things stand in a word or two, a dot in `ink` before it.
    public void Say(string text, Brush ink) =>
        Stand(Led(new Ellipse { Width = Dot, Height = Dot, Fill = ink }, text), text);

    /// The AI works on the board; `tool`, what it calls now, is in the tooltip. The ring goes on turning from one tool to
    /// the next.
    public void Work(string? tool)
    {
        const double Ring = 13, Thick = 2;
        string text = Tr("AI 작업 중", "AI working");
        if (working is null || stand.Child != working) Stand(working = Led(new WorkRing(Ring, Thick, Theme.P.TextFaint), text), text);
        stand.ToolTip = tool is null ? text : text + ", " + tool;
    }

    /// Nothing to say.
    public void Rest() => Stand(null, "");

    /// Who is here, by name in the tooltip.
    public void ShowPeople(IReadOnlyList<string> nicks) => Stand(BoardAvatar.Row(nicks), string.Join(", ", nicks));

    /// Faint words with `mark` before them.
    private static DockPanel Led(FrameworkElement mark, string text)
    {
        mark.Margin = new Thickness(0, 0, 7, 0);
        mark.VerticalAlignment = VerticalAlignment.Center;
        DockPanel.SetDock(mark, Dock.Left);
        var row = new DockPanel();
        row.Children.Add(mark);
        row.Children.Add(Theme.T(text, WordSize, Theme.P.TextFaint));
        return row;
    }

    private void Stand(UIElement? content, string words)
    {
        stand.Child = content;
        stand.ToolTip = words.Length > 0 ? words : null;
        AutomationProperties.SetName(stand, words);
    }

    private static string KeyOf(BoardChatTab tab) => tab == BoardChatTab.Team ? TeamKey : AiKey;
}
