using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The view's own buttons over the board's head: at its start the way back, the board list and a new board, at its end
/// the way into a window and the launcher's pin. Where the head has no room left the two words go and their icons stay.
internal sealed partial class LauncherBoard
{
    private const char WindowGlyph = '\uE740', PinGlyph = '\uE718', PinnedGlyph = '\uE840';
    private const double LeadEnd = 4, TailStart = 2, TailEnd = 12, IconGap = 6;

    private readonly StackPanel lead = Row(HorizontalAlignment.Left), tail = Row(HorizontalAlignment.Right);
    private readonly TextBlock[] words = new TextBlock[2];
    private double leadStart;

    private static StackPanel Row(HorizontalAlignment side) => new()
    {
        Orientation = Orientation.Horizontal,
        HorizontalAlignment = side,
        VerticalAlignment = VerticalAlignment.Top,
        Height = BoardHeaderBar.BarHeight,
    };

    private void BuildHead()
    {
        Children.Add(lead);
        Children.Add(tail);
        DressHead();
    }

    /// Where the first button starts, clear of the launcher's own at that corner.
    public void SetLeadStart(double at)
    {
        if (leadStart == at) return;
        leadStart = at;
        FitHead();
    }

    /// The buttons as the theme, the language and the pin are now.
    public void DressHead()
    {
        bool held = lead.IsKeyboardFocusWithin || tail.IsKeyboardFocusWithin; // by a button about to go
        lead.Children.Clear();
        lead.Children.Add(BoardHeaderBar.Icon(G.Back, Tr("홈", "Home"), actions.Home, BackArrow.Size));
        lead.Children.Add(Worded(0, BoardFoldTab.ListGlyph, Tr("보드 목록", "Boards"), () => room?.ToggleSide()));
        lead.Children.Add(Worded(1, G.Add, Tr("새 보드", "New board"), () => room?.NewBoard()));

        bool pinned = actions.Pinned();
        tail.Children.Clear();
        tail.Children.Add(BoardHeaderBar.Icon(WindowGlyph, Tr("창으로 열기 (Ctrl+Shift+O)", "Open in a Window (Ctrl+Shift+O)"), actions.OpenInWindow));
        var pin = (InvokeBorder)BoardHeaderBar.Icon(pinned ? PinnedGlyph : PinGlyph, pinned ? Tr("고정 해제", "Unpin") : Tr("맨 위에 고정", "Pin to top"), actions.TogglePin);
        pin.IsOn = actions.Pinned;
        if (pinned) ((TextBlock)pin.Child).Foreground = Theme.P.Accent;
        tail.Children.Add(pin);
        FitHead();
        if (held) FocusBoard();
    }

    private SmoothBorder Worded(int at, char glyph, string name, Action click)
    {
        var icon = Theme.Glyph(glyph, 13, Theme.P.TextDim);
        words[at] = Theme.Label(name, BoardHeaderBar.WordSize, Theme.P.TextDim, inBorder: true);
        words[at].Margin = new Thickness(IconGap, 0, 0, 0);
        return BoardHeaderBar.Words(name, click, icon, words[at]);
    }

    private void FitHead()
    {
        lead.Margin = new Thickness(leadStart, 0, 0, 0);
        tail.Margin = new Thickness(0, 0, TailEnd, 0);
        double end = Wide(tail) + TailStart; // the head keeps its own gap before what is laid over it
        ShowWords(true);
        if (ActualWidth > 0 && ActualWidth - Wide(lead) - end < BoardHeaderBar.LeastRoom) ShowWords(false);
        room?.SetHead(Wide(lead) + LeadEnd, end);
    }

    private void ShowWords(bool on)
    {
        foreach (var word in words) word.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
    }

    private static double Wide(FrameworkElement part) => Math.Ceiling(NaturalWidth.Of(part));
}
