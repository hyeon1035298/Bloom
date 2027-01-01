using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Ai;

namespace Bloom.Ui;

/// A long conversation is drawn from its end, a screenful at first: each message takes some milliseconds to lay out. The
/// others stand in the list as gaps (MessageGap) about as tall as they will be, so the scroll bar has its size from the
/// start, and are drawn, a few at a time, once the reader is within a screenful of them, wherever that is: scrolled,
/// dragged or jumped to. A message drawn takes its height out of its gap, so nothing that is seen moves. When nothing is
/// missing near the reader nothing runs.
internal sealed partial class ChatView
{
    /// How long one step goes on measuring further messages before the window gets its turn, in ms. Arranging them takes
    /// about as long again.
    private const double StepMs = 4;

    /// The view's height while it is not laid out yet, and its width.
    private const double ViewTall = 900, ViewWide = 700;

    /// Where each message starts were they all as tall as guessed, and after them where the last one ends.
    private double[] guessed = [0];

    /// Shown since the last layout: the end is not known to fill the view yet (Settle).
    private bool opening;

    /// Scrolled went out since a step began (DrawStep).
    private bool told;

    private DispatcherOperation? drawing;

    private double Guess(int from, int to) => guessed[to] - guessed[from];

    /// Every message's height guessed from its lines; Settle makes the guesses right on the whole.
    private void GuessAll(ChatThread t)
    {
        double wide = stack.ActualWidth > 0 ? stack.ActualWidth : ViewWide;
        guessed = new double[t.Messages.Count + 1];
        for (int i = 0; i < t.Messages.Count; i++)
        {
            var m = t.Messages[i];
            int lines = 1;
            double line = 0;
            foreach (char c in m.Text)
            {
                if (c != '\n' && (line += c < '\u1100' ? 8 : 14) <= wide) continue;
                lines++;
                line = 0;
            }
            guessed[i + 1] = guessed[i] + lines * WideAnswer.QuestionLine + (m.Role == "user" ? 36 : 56);
        }
    }

    /// The first message of the last screenful.
    private int EndFrom()
    {
        int from = guessed.Length - 1;
        double view = scroll.ViewportHeight > 0 ? scroll.ViewportHeight : ViewTall;
        while (from > 0 && Guess(from, guessed.Length - 1) < view) from--;
        return from;
    }

    private MessageGap Gap(ChatThread t, int from, int to, double tall) => new(from, to, tall, t.Messages, ScrollTo);

    /// Message `i` drawn, at the place `at` in the list → how many rows of the list it takes: the line that says a
    /// conversation went on in T3 comes with the message it stands under.
    private int Put(ChatThread t, int i, int at)
    {
        var m = t.Messages[i];
        var el = BuildOrSkip(m, t, whoseShown);
        built[m] = el;
        builtText[m] = Key(m);
        stack.Children.Insert(at, el);
        if (t.Handoff is not { } h || OpenHandoff is null || i != Math.Min(h.At, t.Messages.Count) - 1) return 1;
        stack.Children.Insert(at + 1, HandoffLine(h));
        return 2;
    }

    /// Messages of `gap` drawn, from its first one `down` or from its last one up, until `enough` (asked after each).
    private void Draw(ChatThread t, MessageGap gap, bool down, Func<bool> enough)
    {
        var room = new Size(stack.ActualWidth, double.PositiveInfinity); // as the list measures them: done once
        do
        {
            int i = down ? gap.From++ : --gap.To;
            int at = stack.Children.IndexOf(gap) + (down ? 0 : 1);
            double took = 0;
            for (int rows = Put(t, i, at); rows > 0; rows--)
            {
                var row = stack.Children[at + rows - 1];
                row.Measure(room);
                took += row.DesiredSize.Height;
            }
            gap.Give(took, Guess(gap.From, gap.To));
        }
        while (!gap.Empty && !enough());
        if (gap.Empty) stack.Children.Remove(gap);
    }

    /// `gap` parted before message `i` → the part that starts with it.
    private MessageGap Part(ChatThread t, MessageGap gap, int i)
    {
        if (i <= gap.From) return gap;
        double over = gap.Tall * Guess(gap.From, i) / Guess(gap.From, gap.To);
        var rest = Gap(t, i, gap.To, gap.Tall - over);
        gap.To = i;
        gap.Tall = over;
        stack.Children.Insert(stack.Children.IndexOf(gap) + 1, rest);
        return rest;
    }

    /// Before what was just drawn from the end is seen: the guesses are scaled by what those messages really take, and
    /// what they leave of the view is filled.
    private void Settle()
    {
        if (!opening || shown is not { } t || !IsVisible || scroll.ViewportHeight <= 0) return;
        opening = false;
        if (stack.Children.OfType<MessageGap>().FirstOrDefault() is not { } gap) return;
        double drawn = stack.Children.OfType<FrameworkElement>().Where(row => row != gap).Sum(row => row.DesiredSize.Height);
        double scale = Math.Clamp(drawn / Guess(gap.To, guessed.Length - 1), 0.5, 3);
        for (int i = 0; i < guessed.Length; i++) guessed[i] *= scale;
        gap.Tall = Guess(gap.From, gap.To);
        double missing = scroll.ViewportHeight - drawn;
        if (missing > 0)
        {
            int last = gap.To;
            Draw(t, gap, down: false, () => Enumerable.Range(gap.To, last - gap.To).Sum(i => built[t.Messages[i]].DesiredSize.Height) >= missing);
        }
        scroll.ScrollToEnd();
    }

    /// The conversation shown is laid out: at its end, and what is near the reader follows.
    private void Opened()
    {
        Settle();
        scroll.ScrollToEnd();
        DrawSoon();
    }

    /// The gap to draw next: one that is `seen`, else the nearest within a screenful of the view; null when nothing is
    /// missing.
    private MessageGap? Missing(out bool seen)
    {
        double top = scroll.VerticalOffset - stack.Margin.Top, view = scroll.ViewportHeight, least = double.PositiveInfinity;
        MessageGap? next = null;
        foreach (var gap in stack.Children.OfType<MessageGap>())
        {
            double y = VisualTreeHelper.GetOffset(gap).Y, away = Math.Max(y - (top + view), top - (y + gap.ActualHeight));
            if (away >= least || away > view) continue;
            least = away;
            next = gap;
        }
        seen = least < 0;
        return next;
    }

    private void DrawSoon()
    {
        if (!IsVisible || opening || scroll.ViewportHeight <= 0 || Missing(out bool seen) is null) return;
        // what is missing where one looks comes before the keys and the mouse get further ahead of it
        var when = seen ? DispatcherPriority.Input : DispatcherPriority.Background;
        if (drawing is { Status: DispatcherOperationStatus.Pending }) drawing.Priority = when;
        else drawing = Dispatcher.BeginInvoke(DrawStep, when);
    }

    /// One step of what is missing near the reader. What is read stays where it is: the first message seen, or in the
    /// middle of a gap the one that is at the view's top by the guess.
    private void DrawStep()
    {
        drawing = null;
        // another number of messages: Update is on its way and draws the conversation anew
        if (shown is not { } t || t.Messages.Count != builtCount || !IsVisible || Missing(out _) is not { } gap) return;
        double offset = scroll.VerticalOffset, top = offset - stack.Margin.Top, view = scroll.ViewportHeight, y = VisualTreeHelper.GetOffset(gap).Y;
        var (held, was) = Held(top, top + view);
        bool down = y >= top;
        ChatMessage? aimed = null;
        double over = 0; // how much of `aimed` is above the view's top, as a share of its height
        if (!down && y + gap.ActualHeight >= top + view)
        {
            // the view lies inside it: on from the message that would be at its top
            double share = (top - y) / gap.Tall * Guess(gap.From, gap.To);
            int i = gap.From;
            while (i < gap.To - 1 && Guess(gap.From, i + 1) <= share) i++;
            over = Math.Min(1, (share - Guess(gap.From, i)) / Guess(i, i + 1));
            aimed = t.Messages[i];
            gap = Part(t, gap, i);
            down = true;
        }
        told = false;
        var watch = Stopwatch.StartNew();
        Draw(t, gap, down, () => watch.Elapsed.TotalMilliseconds >= StepMs);
        scroll.UpdateLayout();
        if (aimed is not null)
        {
            held = built[aimed]; // however far its height was from the guess, the same share of it is above the top
            was = top - over * held.ActualHeight;
        }
        // where the conversation begins in view, its beginning stays: a first message taller than its gap pushes the rest down
        double moved = held is null || top <= 0 ? 0 : VisualTreeHelper.GetOffset(held).Y - was;
        if (Math.Abs(moved) >= 0.5)
        {
            scroll.ScrollToVerticalOffset(offset + moved);
            scroll.UpdateLayout();
        }
        if (!told) Scrolled?.Invoke(); // the messages have other places now though the view and the whole height are as before
        DrawSoon();
    }

    /// The first message seen between `top` and `bottom` and where it is: it stays there while others are drawn over it.
    private (FrameworkElement? Row, double Y) Held(double top, double bottom)
    {
        foreach (var row in stack.Children.OfType<FrameworkElement>())
        {
            double y = VisualTreeHelper.GetOffset(row).Y;
            if (y >= bottom) break;
            if (row is not MessageGap && y + row.ActualHeight > top) return (row, y);
        }
        return (null, 0);
    }

    /// Tells the gap message `i` is in, null when it is drawn. Asked for one message after another, in their order: the
    /// gaps are gone through once for all of them.
    private Func<int, MessageGap?> GapsInOrder()
    {
        var gaps = stack.Children.OfType<MessageGap>().ToList();
        int next = 0;
        return i =>
        {
            while (next < gaps.Count && gaps[next].To <= i) next++;
            return next < gaps.Count && gaps[next].From <= i ? gaps[next] : null;
        };
    }

    /// Draws a message that is still missing, where it stands in the list, with as many after it as a step takes.
    private void Reach(ChatMessage m)
    {
        if (built.ContainsKey(m) || shown is not { } t || t.Messages.Count != builtCount) return;
        int i = t.Messages.IndexOf(m);
        if (i < 0 || GapsInOrder()(i) is not { } gap) return;
        var watch = Stopwatch.StartNew();
        Draw(t, Part(t, gap, i), down: true, () => watch.Elapsed.TotalMilliseconds >= StepMs);
        scroll.UpdateLayout();
    }

    /// Where messages of `t` start in the scrolled content (about where, while one isn't drawn); null when it isn't what is
    /// shown or one of them isn't laid out yet. `at`: their places in the conversation, in order.
    public List<double>? TopsOf(ChatThread t, IEnumerable<int> at)
    {
        if (!ReferenceEquals(t, shown)) return null;
        var gapOf = GapsInOrder();
        var tops = new List<double>();
        foreach (int i in at)
        {
            double y;
            if (built.TryGetValue(t.Messages[i], out var row))
            {
                if (!row.IsArrangeValid || !stack.IsAncestorOf(row)) return null;
                y = row.TransformToAncestor(stack).Transform(new Point()).Y;
            }
            else if (gapOf(i) is { IsArrangeValid: true } gap)
                y = VisualTreeHelper.GetOffset(gap).Y + gap.ActualHeight * Guess(gap.From, i) / Guess(gap.From, gap.To);
            else return null;
            tops.Add(y + stack.Margin.Top);
        }
        return tops;
    }
}
