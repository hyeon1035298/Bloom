using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Search;

namespace Bloom.Ui;

/// The measures and small parts every column of the lab is made of: section heads, hairlines, keys with a mark, the
/// buttons of the top line and the large one at a column's foot.
internal static class StudioLook
{
    /// The column of what is chosen.
    public const double Right = 262;

    /// The rail of jobs and the column of things to choose.
    public static double Rail => 96;
    public static double Left => 212;

    /// The top line's height.
    public const double Top = 60;

    /// The two columns in a window narrower than this.
    public const double NarrowWindow = 1000, LeftNarrow = 180, RightNarrow = 232;

    public const char HandGlyph = '\uED5F', GridGlyph = '\uE80A', DropGlyph = '\uEF3C', OpenFileGlyph = '\uE8E5', PictureGlyph = '\uE8B9', MoreGlyph = '\uE712', SortGlyph = '\uE8CB';

    /// Words over a group of rows or fields.
    public static TextBlock Head(string text) => CardWords.Title(text, line: 22);

    /// Head as the first line of a group in the left column, with `tail` at its right.
    public static FrameworkElement GroupHead(string text, FrameworkElement? tail = null)
    {
        var line = new DockPanel { Height = 30, Margin = new Thickness(18, 6, 18, 0) };
        if (tail is not null)
        {
            DockPanel.SetDock(tail, Dock.Right);
            line.Children.Add(tail);
        }
        line.Children.Add(Head(text));
        return line;
    }

    /// Between two groups of a column.
    public static FrameworkElement GroupRule() => StudioRule.Across(new Thickness(12, 10, 12, 2));

    /// A key that is only a mark: no fill until the pointer is over it, or `tile` a filled one.
    public static StudioButton Key(char glyph, string tip, Action<SmoothBorder> click, double size = 28, bool tile = false, double mark = 13)
        => Key(Theme.Glyph(glyph, mark, Theme.P.TextDim), tip, click, size, tile);

    public static StudioButton Key(FrameworkElement mark, string tip, Action<SmoothBorder> click, double size = 28, bool tile = false)
    {
        mark.HorizontalAlignment = HorizontalAlignment.Center;
        mark.VerticalAlignment = VerticalAlignment.Center;
        var b = new StudioButton { Width = size, Height = size, Role = () => Radii.Control(size), Background = Brushes.Transparent, Child = mark, ToolTip = tip, VerticalAlignment = VerticalAlignment.Center };
        if (tile) ButtonLook.Quiet(b);
        else Hovered(b);
        return Pressed(b, () => click(b));
    }

    /// A button of the top line and of a column: a mark and words on a tile.
    public static SmoothBorder Button(char? glyph, string label, Action click, double height = ActionButton.SmallHeight)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        if (glyph is { } g)
        {
            var mark = Theme.Glyph(g, 12, Theme.P.Text);
            mark.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(mark);
        }
        row.Children.Add(Theme.Label(label, height == ActionButton.StepHeight ? ActionButton.StepSize : TextSize.Note, Theme.P.Text, inBorder: true));
        var button = ButtonLook.Quiet(new StudioButton { Height = height, Role = () => Radii.Control(height), Padding = new Thickness(13, 0, 13, 0), Child = row, VerticalAlignment = VerticalAlignment.Center });
        button.Bind(click, label);
        return button;
    }

    /// The main step of a column, as wide as it is given; `main` false: a lesser one beside or in place of it.
    public static SmoothBorder Big(char? glyph, string label, Action click, bool main = true)
    {
        var b = (InvokeBorder)ActionButton.Step(label, () =>
        {
            HandOver(Keyboard.FocusedElement as FrameworkElement);
            click();
        }, main ? ButtonTone.Accent : ButtonTone.Plain);
        if (glyph is { } g)
        {
            // Two buttons share the narrow properties foot.
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var mark = Theme.Glyph(g, 13, main ? Theme.P.MainInk : Theme.P.Text);
            mark.Margin = new Thickness(0, 0, 8, 0);
            row.Children.Add(mark);
            var words = b.Child;
            b.Child = row;
            row.Children.Add(words);
            b.Padding = new Thickness(8, 0, 8, 0);
        }
        b.TakeKeyboard();
        return b;
    }

    /// The pointer of the select tool.
    public static FrameworkElement Arrow() => new Path
    {
        Data = Geometry.Parse("M0,0 L0,12.2 L3.3,9.4 L5.4,14 L7.4,13.1 L5.3,8.6 L9.6,8.3 Z"),
        Fill = Theme.P.TextDim,
        Width = 10,
        Height = 14,
        Stretch = Stretch.Uniform,
    };

    public static T Hovered<T>(T b) where T : SmoothBorder
    {
        ButtonPress.On(b, over => b.Background = over ? Theme.P.Hover : Brushes.Transparent);
        return b;
    }

    public static StudioButton Pressed(StudioButton b, Action click)
    {
        b.Bind(click);
        return b;
    }

    /// The value being typed in the field that `focused` is in, handed over: a button takes no keyboard focus, so pressing
    /// one does not leave the field, and what the button does is to count the value in.
    internal static void HandOver(FrameworkElement? focused)
    {
        for (var at = focused; at is not null; at = at.Parent as FrameworkElement)
        {
            if (at is StudioField field) field.Take();
            else if (at is StudioText text) text.Take();
        }
    }

    /// A ScrollViewer with Bloom's thin bar.
    public static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Focusable = false,
        Template = Launcher.ThinScroll(),
    };

    /// `copy` puts something on the clipboard; the key shows a check for a moment when it did.
    public static SmoothBorder CopyKey(string tip, Func<bool> copy)
    {
        var mark = Theme.Glyph(G.Copy, 13, Theme.P.TextDim);
        var back = new System.Windows.Threading.DispatcherTimer { Interval = LabClipboard.FlashFor };
        back.Tick += (_, _) =>
        {
            back.Stop();
            mark.Text = G.Copy.ToString();
        };
        return Key(mark, tip, _ =>
        {
            if (!copy()) return;
            mark.Text = G.Check.ToString();
            back.Stop();
            back.Start();
        }, 28);
    }
}
