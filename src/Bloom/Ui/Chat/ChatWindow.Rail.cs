using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Ai;

namespace Bloom.Ui;

/// The rail "이 대화의 질문" right of the reading line: the open conversation's own messages (a T3 thread's too), one
/// line each; a click scrolls to that message and the one being read stands out by its ink and weight (QuestionRail). It
/// shows where the window leaves room beside the line (ChatLayout.RailFits) and from QuestionRail.Least questions on; not
/// on the lab side nor on a new chat's page.
/// Also the window's widths: FitSide, ApplyLayout and LayPage fit the side, the line and the composer to the window (ChatLayout).
internal sealed partial class ChatWindow
{
    private readonly TextBlock railHead = Theme.T(Tr("이 대화의 질문", "Questions in this chat"), SideSpace.HeadWords, Theme.P.Text, Theme.Semi, false);
    private readonly StackPanel railEntries = new();
    private readonly ScrollViewer railScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly List<(int At, Border Entry, TextBlock Words)> railShown = new(); // At: the message's place in the conversation
    private Border railBox = null!;
    private ChatThread? railFor;
    private int railCount = -1, railMarked = -1;

    /// How far under the head the rail starts, and the room under its own words.
    private const double RailTop = 20, RailWordsBelow = 8;

    /// The conversation from the head, and the composer from the page's foot and from what is over it.
    private const double ComposerTop = 12;
    private const double TalkInset = 18;
    private const double ComposerFoot = 20;

    private FrameworkElement BuildRail()
    {
        var col = new Grid();
        col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        railHead.Margin = new Thickness(0, 0, 0, RailWordsBelow);
        col.Children.Add(railHead);
        railScroll.Template = Launcher.ThinScroll();
        railScroll.Content = railEntries;
        // an entry marked before the rail was laid out, or before it was as high as it is now, could not be scrolled to
        railScroll.ScrollChanged += (_, e) =>
        {
            if (e.ExtentHeightChange != 0 || e.ViewportHeightChange != 0) ShowMarked();
        };
        Grid.SetRow(railScroll, 1);
        col.Children.Add(railScroll);
        railBox = new Border
        {
            Child = col,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed,
            Background = Brushes.Transparent,
        };
        return railBox;
    }

    /// The side's width in a window `width` wide; none beside the lab's page.
    private void FitSide(double width)
    {
        double side = labSide ? 0 : ChatLayout.SideOf(width) - SideLine;
        if (sideColumn.Width.Value != side) sideColumn.Width = new GridLength(side);
    }

    /// The window's width changed: the step for it, then the rail.
    private void ApplyLayout()
    {
        layout = ChatLayout.For(root.ActualWidth);
        PaintRail();
    }

    /// The page's size changed, or what it shows: the line's room at both sides and the head's, and the rail.
    private void LayPage()
    {
        var edge = pageCard.Edges; // the card ends before the window does, and its page with it
        double inset = ChatLayout.InsetOf(main.ActualWidth - edge.Right);
        threadBar.Margin = new Thickness(inset, 0, BarEnd, 0);
        composerCard.MaxWidth = layout.Read;
        chat.ReadWidth = layout.Read;
        chat.Margin = new Thickness(0, 0, edge.Right, 0);
        if (fresh) LayNewPage(main.ActualHeight - BarHeight - edge.Bottom, inset, edge);
        else
        {
            chat.Around = new Thickness(inset, TalkInset, inset, ComposerTop - WideAnswer.AnswerAfter); // the last answer brings room of its own
            composerCard.Margin = new Thickness(inset, 0, inset + edge.Right, ComposerFoot + edge.Bottom);
        }
        ShowBreakHint();
        PaintRail();
    }

    /// The rail as the conversation is: its entries when its questions changed (`again`: always), where it stands and
    /// whether it shows, and the mark.
    private void PaintRail() => PaintRail(false);

    private void PaintRail(bool again)
    {
        if (railBox is null) return; // the conversation scrolled before the rail was made
        double page = main.ActualWidth - pageCard.Edges.Right;
        if (again || !ReferenceEquals(railFor, thread) || railCount != thread.Messages.Count) RailEntries();
        bool show = !labSide && layout.RailFits(page) && railShown.Count >= QuestionRail.Least;
        railBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        railBox.Width = layout.Rail;
        railBox.Margin = new Thickness(layout.RailLeft(page), RailTop, 0, 0);
        railBox.MaxHeight = Math.Max(0, chat.ActualHeight - RailTop * 2);
        MarkRail();
    }

    private void RailEntries()
    {
        railFor = thread;
        railCount = thread.Messages.Count;
        railMarked = -1;
        railEntries.Children.Clear();
        railShown.Clear();
        foreach (var (at, line) in QuestionRail.Entries(thread.Messages))
        {
            var m = thread.Messages[at];
            var words = Theme.T(line, 13, Theme.P.TextDim, Theme.Regular);
            var entry = new Border
            {
                Padding = new Thickness(0, 5, 0, 6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = words,
                ToolTip = line,
            };
            entry.MouseEnter += (_, _) => words.Foreground = Theme.P.Text;
            entry.MouseLeave += (_, _) => words.Foreground = railShown.FindIndex(x => ReferenceEquals(x.Entry, entry)) == railMarked ? Theme.P.Text : Theme.P.TextDim;
            entry.MouseLeftButtonUp += (_, e) =>
            {
                chat.ScrollTo(m);
                e.Handled = true;
            };
            railEntries.Children.Add(entry);
            railShown.Add((at, entry, words));
        }
    }

    /// The entry of the question being read in the text's own ink and a heavier weight.
    private void MarkRail()
    {
        if (chat.TopsOf(thread, railShown.Select(x => x.At)) is not { } tops) return; // not laid out yet: the next scroll event marks it
        var (offset, viewport, extent) = chat.ScrollState;
        int now = QuestionRail.Current(tops, offset, viewport, extent);
        if (now == railMarked) return;
        railMarked = now;
        for (int i = 0; i < railShown.Count; i++)
        {
            bool on = i == now;
            var words = railShown[i].Words;
            words.Foreground = on ? Theme.P.Text : Theme.P.TextDim;
            words.FontWeight = on ? Theme.Semi : Theme.Regular;
        }
        ShowMarked();
    }

    private void ShowMarked()
    {
        if (railMarked >= 0) railShown[railMarked].Entry.BringIntoView();
    }

    /// QA: the rail's entries as listed.
    internal IReadOnlyList<string> RailForQa => railShown.Select(x => x.Words.Text).ToList();
}
