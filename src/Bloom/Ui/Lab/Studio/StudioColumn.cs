using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// The left column's page: groups of rows under their heads, scrolled together.
internal sealed class StudioColumn : ContentControl
{
    /// The room over a column's first head.
    public const double Above = 4;

    private readonly StackPanel list = new() { Margin = new Thickness(0, Above, 0, 12) };

    public StudioColumn()
    {
        Focusable = false;
        Content = StudioLook.Scroll(list);
    }

    /// Emptied, to be filled again.
    public StudioColumn Clear()
    {
        list.Children.Clear();
        return this;
    }

    /// A group's head, under a hairline when there is a group above it.
    public StudioColumn Group(string head, FrameworkElement? tail = null)
    {
        if (list.Children.Count > 0) list.Children.Add(StudioLook.GroupRule());
        list.Children.Add(StudioLook.GroupHead(head, tail));
        return this;
    }

    /// A smaller head inside a group ("1줄").
    public StudioColumn Sub(string head)
    {
        var t = StudioLook.Head(head);
        t.Margin = new Thickness(18, 5, 18, 4);
        list.Children.Add(t);
        return this;
    }

    public StudioColumn Add(UIElement row)
    {
        list.Children.Add(row);
        return this;
    }
}
