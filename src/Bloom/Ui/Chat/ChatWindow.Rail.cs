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
/// line each; a click scrolls to that message and the one being read is marked (QuestionRail). It shows where the window
/// leaves room beside the line (ChatLayout.RailFits) and from QuestionRail.Least questions on; not on the lab side.
/// Also the window's widths: ApplyLayout steps the list, the line and the composer with the window (ChatLayout).
internal sealed partial class ChatWindow
{
    private readonly StackPanel railEntries = new();
    private readonly ScrollViewer railScroll = new() { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false };
    private readonly List<(ChatMessage Message, SmoothBorder Entry, TextBlock Words)> railShown = new();
    private SmoothBorder railBox = null!;
    private ChatThread? railFor;
    private int railCount = -1, railMarked = -1;

    /// How far under the bar the rail starts, and its words' left inset past its line.
    private const double RailTop = 30, RailInset = 12;

    private FrameworkElement BuildRail()
    {
        var col = new Grid();
        col.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        col.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        var head = Theme.T(Tr("이 대화의 질문", "Questions in this chat"), 11, Theme.P.TextFaint, Theme.Regular, false);
        head.Margin = new Thickness(RailInset + 1, 0, 0, 8);
        col.Children.Add(head);
        railScroll.Template = Launcher.ThinScroll();
        railScroll.Content = railEntries;
        Grid.SetRow(railScroll, 1);
        col.Children.Add(railScroll);
        railBox = new SmoothBorder
        {
            Child = col,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Top,
            Visibility = Visibility.Collapsed,
            Background = Brushes.Transparent,
        };
        return railBox;
    }

    /// The window's width changed: the list's, the line's and the composer's widths for it, then the rail.
    private void ApplyLayout()
    {
        var now = ChatLayout.For(root.ActualWidth);
        if (now != layout)
        {
            layout = now;
            chat.ReadWidth = layout.Read;
            composerCard.MaxWidth = layout.Read;
            if (!labFootInChat) labFootCard.MaxWidth = labPending.MaxWidth = layout.Read;
            PaintAccount(); // its usage bar is drawn to the list's width
            if (labSide) LayoutLab(); // 새 실험's cards are drawn for the step
        }
        SizeSide();
        PaintRail();
    }

    private void SizeSide()
    {
        sideColumn.Width = new GridLength(IsT3Chat ? Math.Clamp(Math.Round(root.ActualWidth * 0.272), 212, 280) : layout.Side);
    }

    /// Only the regular T3 chat uses the tighter list and composer. Restore the original values for Lab and local chats.
    private void PaintChatFrame()
    {
        bool linked = IsT3Chat;
        SizeSide();
        sidePanel.Background = linked && !UiStyle.Dew && !Theme.P.Dark ? Theme.P.Card : null;
        main.Background = linked && !UiStyle.Dew && Theme.P.Dark ? Theme.P.Card : null;
        sidePanel.RowDefinitions[0].Height = new GridLength(linked && !UiStyle.Dew ? 44 : 52);
        composerCard.Margin = linked ? new Thickness(16, 4, 16, 16) : new Thickness(24, 4, 24, 14);
        if (composerCard is SmoothBorder card)
        {
            card.Background = linked && Theme.P.Dark ? Theme.P.Card : Theme.P.Popup;
            card.BorderBrush = linked ? Theme.P.Edge : Theme.P.CardLine;
        }
        sendKey.CornerRadius = new CornerRadius(linked ? 9 : 16);
        input.MinHeight = linked ? 42 : 40;
    }

    /// The rail as the conversation is: its entries when its questions changed (`again`: always), where it stands and
    /// whether it shows, and the mark.
    private void PaintRail() => PaintRail(false);

    private void PaintRail(bool again)
    {
        if (railBox is null) return; // the conversation scrolled before the rail was made
        double page = main.ActualWidth;
        if (again || !ReferenceEquals(railFor, thread) || railCount != thread.Messages.Count) RailEntries();
        bool show = !labSide && layout.RailFits(page) && railShown.Count >= QuestionRail.Least;
        railBox.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
        if (!show) return;
        railBox.Width = layout.Rail;
        railBox.Margin = new Thickness(layout.RailLeft(page), RailTop, 0, 0);
        railBox.MaxHeight = System.Math.Max(0, chat.ActualHeight - RailTop * 2);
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
            var words = Theme.T(line, 12.5, Theme.P.TextDim, Theme.Regular, false);
            words.TextTrimming = TextTrimming.CharacterEllipsis;
            words.TextWrapping = TextWrapping.NoWrap;
            var entry = new SmoothBorder
            {
                BorderBrush = Theme.P.Line,
                BorderThickness = new Thickness(1, 0, 0, 0),
                Padding = new Thickness(RailInset, 5, 0, 6),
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
            railShown.Add((m, entry, words));
        }
    }

    /// The entry of the question being read in the text colour, its line drawn.
    private void MarkRail()
    {
        var tops = new List<double>();
        foreach (var (m, _, _) in railShown)
        {
            if (chat.TopOf(m) is not { } top) return; // not laid out yet: the next scroll event marks it
            tops.Add(top);
        }
        var (offset, viewport, extent) = chat.ScrollState;
        int now = QuestionRail.Current(tops, offset, viewport, extent);
        if (now == railMarked) return;
        railMarked = now;
        for (int i = 0; i < railShown.Count; i++)
        {
            bool on = i == now;
            var (_, entry, words) = railShown[i];
            entry.BorderBrush = on ? Theme.P.Text : Theme.P.Line;
            words.Foreground = on ? Theme.P.Text : Theme.P.TextDim;
            words.FontWeight = on ? Theme.Semi : Theme.Regular;
        }
        if (now >= 0) railShown[now].Entry.BringIntoView();
    }

    /// QA: the rail's entries as listed.
    internal IReadOnlyList<string> RailForQa => railShown.Select(x => x.Words.Text).ToList();
}
