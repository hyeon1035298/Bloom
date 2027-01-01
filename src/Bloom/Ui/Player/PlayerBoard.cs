using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// Each part of the mini player where PlayerPlan puts it for the size and for what there is to show.
/// A part without a place is not there at all.
internal sealed class PlayerBoard : Panel
{
    private readonly SortedDictionary<PlayerPart, FrameworkElement> parts = [];
    private PlayerRoom room;
    private PlayerPlan? plan;

    /// The size it takes where it is asked for its own.
    public required Size Own { get; init; }

    /// Before the parts are measured for a plan: the sizes of the words in it.
    public Action<PlayerPlan>? Dress { get; init; }

    public PlayerBoard() => Background = Brushes.Transparent;

    public FrameworkElement this[PlayerPart part]
    {
        get => parts[part];
        set
        {
            if (parts.Remove(part, out var was)) Children.Remove(was);
            parts[part] = value;
            // drawn in the order of PlayerPart, whichever comes first
            int at = 0;
            foreach (var (other, element) in parts)
                if (other < part) at = Children.IndexOf(element) + 1;
            Children.Insert(at, value);
        }
    }

    /// What there is to show. The sizes in it are the board's own to fill in, where there is one (PlayerRoom.There).
    public PlayerRoom Room
    {
        get => room;
        set
        {
            if (value == room) return;
            room = value;
            InvalidateMeasure();
        }
    }

    public PlayerPlan? Plan => plan;

    /// Whether what goes by its words is there, to be measured for the plan.
    private static bool Wanted(PlayerPart part, PlayerRoom room) => part switch
    {
        PlayerPart.Window => true,
        PlayerPart.Source => room.Source.Width > 0,
        PlayerPart.Find => room.Find.Width > 0,
        PlayerPart.Clock or PlayerPart.Left => room.Time,
        PlayerPart.Count => room is { List: true, Count.Width: > 0 },
        PlayerPart.Device => room is { List: true, Output: true },
        _ => false,
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : Own.Width, double.IsFinite(availableSize.Height) ? availableSize.Height : Own.Height);
        var at = PlayerPlan.Shown(room with { Wide = size.Width, High = size.Height });
        Size Of(PlayerPart part, double wide = double.PositiveInfinity)
        {
            if (!parts.TryGetValue(part, out var element)) return default;
            element.Visibility = Visibility.Visible;
            element.Measure(new Size(wide, double.PositiveInfinity));
            return element.DesiredSize;
        }
        Size Words(PlayerPart part) => Wanted(part, at) ? Of(part) : default;
        at = at with
        {
            Source = Words(PlayerPart.Source),
            Window = Words(PlayerPart.Window),
            Find = Words(PlayerPart.Find),
            Clock = Words(PlayerPart.Clock),
            Left = Words(PlayerPart.Left),
            Count = Words(PlayerPart.Count),
            Device = Words(PlayerPart.Device),
        };
        if (at.Note.Height > 0) at = at with { Note = Of(PlayerPart.Note, PlayerPlan.NoteRoom(at)) };
        if (at.List) at = at with { Tabs = Of(PlayerPart.Tabs, PlayerPlan.TabsRoom(at)) };

        plan = PlayerPlan.Of(at);
        Dress?.Invoke(plan);
        foreach (var (part, element) in parts)
        {
            var place = plan[part];
            element.Visibility = place is null ? Visibility.Collapsed : Visibility.Visible;
            if (place is { } p) element.Measure(p.Size);
        }
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        foreach (var (part, element) in parts)
        {
            if (plan?[part] is not { } place) continue;
            Size was = element.RenderSize;
            element.Arrange(place);
            // The initial scene needs the same corner radii as a restyled one,
            // before queued SizeChanged callbacks run.
            if (was != element.RenderSize && part is PlayerPart.Art or PlayerPart.Play && element is SmoothBorder plate)
                plate.Restyle();
        }
        return finalSize;
    }
}
