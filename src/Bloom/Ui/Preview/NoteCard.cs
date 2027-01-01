using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// One of the things inside a chosen result, with the start of its text (a note): its title, when at the end, and a few
/// lines. The first of them stands larger. A click opens it.
internal sealed class NoteCard : SmoothBorder
{
    internal static Brush Plane => Theme.P.Pane;

    private const int FirstLines = 5, Lines = 2;

    public ResultItem Item { get; set; } // this opening's: the same card is kept while it shows the same
    public Action? Clicked, RightClicked;

    public NoteCard(PreviewCard card, bool first)
    {
        Item = card.Item;
        CornerRadius = Radii.Raised;
        Background = Plane;
        Cursor = Cursors.Hand;
        Padding = first ? new Thickness(18, 14, 18, 22) : new Thickness(18, 14, 18, 17);
        var words = new StackPanel();
        var head = new DockPanel();
        if (card.Item.Subtitle is { Length: > 0 } when)
        {
            var time = Theme.T(when, 12, Theme.P.TextFaint, ellipsis: false);
            time.Margin = new Thickness(12, 0, 0, 0);
            DockPanel.SetDock(time, Dock.Right);
            head.Children.Add(time);
        }
        head.Children.Add(Theme.T(Core.Hangul.KeepAll(card.Item.Title), first ? 18 : 15, Theme.P.Text, Theme.Semi));
        words.Children.Add(head);
        if (card.Body.Length > 0)
        {
            var body = first ? PreviewText.Block(card.Body, 15, Theme.P.Text, 26, FirstLines) : PreviewText.Block(card.Body, 14, Theme.P.TextDim, 22, Lines);
            body.Margin = new Thickness(0, first ? 6 : 3, 0, 0);
            words.Children.Add(body);
        }
        Child = words;
        MouseEnter += (_, _) => Background = Theme.P.PaneOver;
        MouseLeave += (_, _) => Background = Plane;
        MouseLeftButtonUp += (_, e) =>
        {
            Clicked?.Invoke();
            e.Handled = true;
        };
        MouseRightButtonUp += (_, e) =>
        {
            RightClicked?.Invoke();
            e.Handled = true;
        };
    }
}
