using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Lab;

namespace Bloom.Ui;

/// The jobs occupy the same rows as a uniform grid. Only the viewport, a spare row on either side and
/// keyboard targets need controls. The containing page scrolls the tools and heading along with these rows.
internal sealed class StudioJobGrid : Panel
{
    private const double CardLeast = 210;
    private const int Spare = 1;
    public const int PictureWidth = 480;
    private readonly IStudioOwner owner;
    private readonly StudioThumbs thumbs;
    private readonly double gap;
    private readonly SortedDictionary<int, StudioHomeCard> cards = new();
    private IReadOnlyList<LabSession> jobs = [];
    private int columns, first, after = 1;
    private int start, end;
    private double row = StudioHomeCard.Tall;
    private bool picturesQueued;

    public StudioJobGrid(IStudioOwner owner, StudioThumbs thumbs, double gap)
    {
        this.owner = owner;
        this.thumbs = thumbs;
        this.gap = gap;
        Margin = new Thickness(-gap / 2, 0, -gap / 2, 0);
        VerticalAlignment = VerticalAlignment.Top;
        IsVisibleChanged += (_, _) => InvalidateMeasure();
        GotKeyboardFocus += (_, _) => InvalidateMeasure();
        LostKeyboardFocus += (_, _) => InvalidateMeasure();
    }

    public void Show(IReadOnlyList<LabSession> sessions)
    {
        jobs = sessions;
        if (cards.Count > 0)
        {
            // Reattach by id, not by slot. Keep an editor in the visual tree even when sorting moves it.
            var had = new Dictionary<string, StudioHomeCard>(StringComparer.Ordinal);
            foreach (var card in cards.Values)
                if (!had.TryAdd(card.Session.Id, card)) Children.Remove(card);
            cards.Clear();
            for (int i = 0; i < jobs.Count && had.Count > 0; i++)
                if (had.Remove(jobs[i].Id, out var card))
                {
                    card.Take(jobs[i]);
                    cards.Add(i, card);
                }
            foreach (var card in had.Values) Children.Remove(card);
        }
        if (jobs.Count == 0) (first, after) = (0, 1);
        InvalidateMeasure();
    }

    /// The visible strip in the grid's own coordinates.
    public void See(double top, double bottom)
    {
        int start = Math.Max(0, (int)Math.Floor(top / row) - Spare);
        int end = Math.Max(start + 1, (int)Math.Ceiling(bottom / row) + Spare);
        if ((start, end) == (first, after)) return;
        (first, after) = (start, end);
        InvalidateMeasure();
    }

    protected override Size MeasureOverride(Size availableSize)
    {
        double width = availableSize.Width;
        columns = Math.Max(2, (int)((width + gap) / (CardLeast + gap)));
        int rows = (jobs.Count + columns - 1) / columns;
        start = Math.Min(first, Math.Max(0, rows - (after - first))) * columns;
        end = Math.Min(jobs.Count, after * columns);
        // Scrolling an inactive window must keep the logical focus it will restore on activation.
        var held = FocusManager.GetFocusedElement(FocusManager.GetFocusScope(this)) as UIElement;
        int focus = -1;
        foreach (var (i, card) in cards)
            if (card.IsKeyboardFocusWithin || held == card || held is not null && card.IsAncestorOf(held)) focus = i;
        foreach (int i in cards.Keys.ToArray())
            if (i != 0 && i != jobs.Count - 1 && (i < start || i >= end) && !cards[i].Editing && !cards[i].IsMouseCaptureWithin
                && (focus < 0 || Math.Abs(i - focus) > 1))
            {
                Children.Remove(cards[i]);
                cards.Remove(i);
            }
        // Entering from another control must land on the first or last job even after a scrollbar jump.
        if (jobs.Count > 0)
        {
            Ensure(0);
            Ensure(jobs.Count - 1);
        }
        for (int i = start; i < end; i++) Ensure(i);
        if (focus >= 0)
        {
            // Tab and Shift+Tab need the real neighbours, not the next visible strip.
            if (focus > 0) Ensure(focus - 1);
            if (focus + 1 < jobs.Count) Ensure(focus + 1);
        }
        int place = 0;
        double height = 0;
        var room = new Size(width / columns, double.PositiveInfinity);
        foreach (var (i, card) in cards)
        {
            // Keep physical tab order without taking the keyboard away from the job that has it.
            if (place >= Children.Count || Children[place] != card)
            {
                if (i == focus && card.Parent == this)
                    Children.RemoveRange(place, Children.IndexOf(card) - place);
                else
                {
                    if (card.Parent == this) Children.Remove(card);
                    Children.Insert(place, card);
                }
            }
            place++;
            AutomationProperties.SetPositionInSet(card, i + 1);
            AutomationProperties.SetSizeOfSet(card, jobs.Count);
            card.Measure(room);
            // The temporary name field must not stretch every row and move a distant scroll position.
            if (!card.Editing) height = Math.Max(height, card.DesiredSize.Height);
        }
        // Layout can run outside a dispatcher callback. Start reads on the dispatcher so their continuations
        // return to the owner of both the thumbnail cache and the controls. Load only cards still on the page.
        if (IsVisible && cards.Count > 0 && !picturesQueued)
        {
            picturesQueued = true;
            Dispatcher.BeginInvoke(LoadPictures, DispatcherPriority.Loaded);
        }
        if (height > 0) row = height;
        return new Size(width, rows * row);
    }

    private void LoadPictures()
    {
        picturesQueued = false;
        if (!IsVisible) return;
        foreach (var (i, card) in cards)
            if (i >= start && i < end) card.Load(thumbs, PictureWidth);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        double width = finalSize.Width / columns;
        foreach (var (i, card) in cards) card.Arrange(new Rect(i % columns * width, i / columns * row, width, row));
        return finalSize;
    }

    private StudioHomeCard Ensure(int index)
    {
        if (!cards.TryGetValue(index, out var card))
        {
            card = new StudioHomeCard(jobs[index], owner, gap / 2);
            cards.Add(index, card);
        }
        return card;
    }

    public void Rename(string id)
    {
        // The menu can outlive its row. Put the editor back before it asks for keyboard focus.
        for (int i = 0; i < jobs.Count; i++)
            if (jobs[i].Id == id)
            {
                var card = Ensure(i);
                if (card.Parent is null) Children.Add(card);
                card.Rename();
                return;
            }
    }
}
