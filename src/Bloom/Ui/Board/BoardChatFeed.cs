using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// One conversation of the board's chat: every message read or heard of, the ones drawn (from FirstShown on), its list,
/// and which came in unseen.
internal sealed class BoardChatFeed
{
    /// Room at the list's sides.
    private const double Side = 16;

    /// Room at the list's foot, over the field.
    private const double Foot = 14;

    public BoardChatFeed(BoardChatTab tab, UIElement? drafts = null)
    {
        Tab = tab;
        // A short conversation rests above the field. A growing draft changes the height of this pair, not the
        // stack of stored messages: WPF can reuse that whole stack's layout instead of walking every row.
        var content = drafts is null ? Stack : new StackPanel { Children = { Stack, drafts } };
        content.Margin = new Thickness(Side, 0, Side, Foot);
        content.VerticalAlignment = VerticalAlignment.Bottom;
        Scroll = new ScrollViewer
        {
            Content = content,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = Launcher.ThinScroll(),
            Focusable = false,
        };
    }

    public BoardChatTab Tab { get; }

    public bool IsAi => Tab == BoardChatTab.Ai;

    public List<BoardChatMessage> All { get; } = [];

    public HashSet<string> Ids { get; } = new(StringComparer.Ordinal);

    public StackPanel Stack { get; } = new();

    public ScrollViewer Scroll { get; }

    /// The room its rows have across in a column `width` wide, never less than `least`.
    public static double Fit(double width, double least)
    {
        return Math.Max(least, Math.Round(width - 2 * Side));
    }

    public int FirstShown { get; set; }

    public bool Loaded { get; set; }

    /// How many came in while the conversation was not looked at, and the first of them.
    public int Unread { get; private set; }

    /// The message the 새 메시지 line stands over while the conversation is looked at, and how many it speaks of.
    public string? NewFrom { get; private set; }

    public int NewCount { get; private set; }

    private string? firstUnread;

    public void Miss(string messageId)
    {
        if (Unread++ == 0) firstUnread = messageId;
    }

    /// It is looked at now: what came in unseen gets its line. True when there was any.
    public bool Open()
    {
        if (Unread == 0) return false;
        (NewFrom, NewCount, Unread, firstUnread) = (firstUnread, Unread, 0, null);
        return true;
    }

    /// The line goes (the user answered, or looked away). True when there was one.
    public bool Seen()
    {
        if (NewFrom is null) return false;
        NewFrom = null;
        return true;
    }

    public void Clear()
    {
        All.Clear();
        Ids.Clear();
        FirstShown = 0;
        Unread = 0;
        firstUnread = null;
        NewFrom = null;
    }
}
