using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The mini player's window: its ground, and on it each part where PlayerPlan puts it for the size and for what there is to
/// show. A part without a place is not there at all.
internal sealed class PlayerBoard : Panel
{
    private readonly FrameworkElement ground;
    private readonly SortedDictionary<PlayerPart, FrameworkElement> parts = [];
    private PlayerRoom room;
    private PlayerPlan? plan;

    /// The size it takes where it is asked for its own.
    public required Size Own { get; init; }

    /// Before the parts are measured for a plan: the sizes of the words in it.
    public Action<PlayerPlan>? Dress { get; init; }

    public PlayerBoard(FrameworkElement ground)
    {
        this.ground = ground;
        Background = Brushes.Transparent;
        Children.Add(ground);
    }

    public FrameworkElement this[PlayerPart part]
    {
        get => parts[part];
        set
        {
            if (parts.Remove(part, out var was)) Children.Remove(was);
            parts[part] = value;
            // drawn in the order of PlayerPart, whichever comes first
            int at = 1;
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
    private bool Wanted(PlayerPart part) => part switch
    {
        PlayerPart.Window or PlayerPart.Source => true,
        PlayerPart.Find => room.Find.Width > 0,
        PlayerPart.Clock or PlayerPart.Left => room is { List: true, Time: true },
        PlayerPart.Count => room is { List: true, Count.Width: > 0 },
        PlayerPart.Device => room is { List: true, Output: true },
        _ => false,
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        var size = new Size(double.IsFinite(availableSize.Width) ? availableSize.Width : Own.Width, double.IsFinite(availableSize.Height) ? availableSize.Height : Own.Height);
        var at = room with { Wide = size.Width, High = size.Height };
        Size Of(PlayerPart part, double wide = double.PositiveInfinity)
        {
            if (!parts.TryGetValue(part, out var element)) return default;
            element.Visibility = Visibility.Visible;
            element.Measure(new Size(wide, double.PositiveInfinity));
            return element.DesiredSize;
        }
        Size Words(PlayerPart part) => Wanted(part) ? Of(part) : default;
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
        if (at.Note.Height > 0) at = at with { Note = Of(PlayerPart.Note, Math.Max(0, size.Width - 4 * PlayerPlan.Edge)) };
        if (at.List) at = at with { Tabs = Of(PlayerPart.Tabs, PlayerPlan.TabsRoom(at)) };

        plan = PlayerPlan.Of(at);
        Dress?.Invoke(plan);
        foreach (var (part, element) in parts)
        {
            var place = plan[part];
            element.Visibility = place is null ? Visibility.Collapsed : Visibility.Visible;
            if (place is { } p) element.Measure(p.Size);
        }
        ground.Measure(size);
        return size;
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        ground.Arrange(new Rect(finalSize));
        foreach (var (part, element) in parts)
            if (plan?[part] is { } place) element.Arrange(place);
        return finalSize;
    }
}
