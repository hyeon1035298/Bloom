using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;

namespace Bloom.Ui;

/// The right column's page: what is chosen named at the top, its values in sections under it, and the main step at the
/// foot.
internal sealed class StudioProps : Grid
{
    private const double HeadHeight = 48, FieldGap = 6;

    /// The room at the column's two sides, and round the title, a section and the foot with it.
    private const double Side = 16;
    private static readonly Thickness RoundTitle = new(Side, 0, Side - 6, 0), RoundSection = new(Side, 10, Side, 10), RoundFoot = new(Side, 10, Side, 16);

    private readonly StackPanel sections = new();
    private readonly ContentControl head = new() { Focusable = false }, foot = new() { Focusable = false };
    private readonly ScrollViewer scroll;

    public StudioProps()
    {
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(HeadHeight) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Children.Add(head);
        var rule = StudioRule.Across();
        SetRow(rule, 1);
        Children.Add(rule);
        scroll = StudioLook.Scroll(sections);
        SetRow(scroll, 2);
        Children.Add(scroll);
        SetRow(foot, 3);
        Children.Add(foot);
    }

    /// The name at the top, faint words after it, and what stands before and at the end of the line.
    public StudioProps Title(string name, string? note = null, FrameworkElement? tail = null, FrameworkElement? lead = null)
    {
        var line = new DockPanel { Margin = RoundTitle };
        if (tail is not null)
        {
            DockPanel.SetDock(tail, Dock.Right);
            line.Children.Add(Free(tail));
        }
        if (lead is not null)
        {
            lead.Margin = new Thickness(0, 0, 10, 0);
            lead.VerticalAlignment = VerticalAlignment.Center;
            line.Children.Add(Free(lead));
        }
        var words = StudioLook.Head(name);
        words.ToolTip = name;
        if (note is { Length: > 0 })
        {
            // the note gives way to the name only when both do not fit
            var both = new Grid { HorizontalAlignment = HorizontalAlignment.Left };
            both.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            both.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            both.Children.Add(words);
            var after = Theme.T(note, TextSize.Aside, Theme.P.TextOnFrame, Theme.Regular, false);
            after.Margin = new Thickness(9, 2, 0, 0);
            SetColumn(after, 1);
            both.Children.Add(after);
            line.Children.Add(both);
        }
        else line.Children.Add(words);
        head.Content = line;
        return this;
    }

    public StudioProps Clear()
    {
        sections.Children.Clear();
        foot.Content = null;
        return this;
    }

    /// A section: its head (null: none) with `tail` at the right, and its lines, with space between groups.
    public StudioProps Section(string? title, FrameworkElement? tail, params UIElement[] lines)
    {
        var box = new StackPanel { Margin = RoundSection };
        if (title is not null)
        {
            var top = new DockPanel { MinHeight = 22, Margin = new Thickness(0, 0, 0, 8) };
            if (tail is not null)
            {
                DockPanel.SetDock(tail, Dock.Right);
                top.Children.Add(Free(tail));
            }
            top.Children.Add(StudioLook.Head(title));
            box.Children.Add(top);
        }
        foreach (var line in lines) box.Children.Add(Free(line));
        sections.Children.Add(box);
        return this;
    }

    /// A control kept from one page to the next leaves the section it stood in, and takes the style shown now.
    private static T Free<T>(T e) where T : UIElement
    {
        if (e is FrameworkElement { Parent: Panel was }) was.Children.Remove(e);
        Restyles.PutBack(e);
        return e;
    }

    /// The main step (and what is said over it) at the column's foot.
    public StudioProps Foot(params UIElement[] lines)
    {
        var box = new StackPanel { Margin = RoundFoot };
        foreach (var line in lines) box.Children.Add(Free(line));
        foot.Content = box;
        return this;
    }

    /// Fields two on a line.
    public static UIElement Pairs(params UIElement[] fields)
    {
        var grid = new UniformGrid { Columns = 2, Margin = new Thickness(-FieldGap / 2, -FieldGap / 2, -FieldGap / 2, -FieldGap / 2) };
        foreach (var f in fields) grid.Children.Add(new Border { Child = f, Margin = new Thickness(FieldGap / 2) });
        return grid;
    }

    /// Words at the left, a control at the right.
    public static FrameworkElement Line(string label, FrameworkElement control, string? tip = null)
    {
        var line = new DockPanel { MinHeight = PickerSpace.Row, Margin = new Thickness(0, 2, 0, 2), ToolTip = tip };
        DockPanel.SetDock(control, Dock.Right);
        control.VerticalAlignment = VerticalAlignment.Center;
        line.Children.Add(control);
        var name = ToolWords.Name(label);
        if (control is StudioCount)
        {
            name.Text = Core.Hangul.KeepAll(label);
            name.TextWrapping = TextWrapping.Wrap;
            name.Margin = new Thickness(0, 0, 6, 0);
        }
        line.Children.Add(name);
        return line;
    }

    /// Words that take as many lines as they need.
    public static TextBlock Words(string text, bool faint = false)
    {
        var t = Theme.T(Core.Hangul.KeepAll(text), TextSize.Aside, faint ? Theme.P.TextOnFrame : Theme.P.TextDim, Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.LineHeight = 20;
        return t;
    }

    /// Words as Words has them that can be selected and copied (an error, a report's sentence).
    public static TextBox Selectable(string text)
    {
        // Only undo marks added for display, never ones that came with the report.
        string shown = Core.Hangul.Unjoin(text) == text ? Core.Hangul.KeepAll(text) : text;
        var box = StudioField.Bare(shown, TextSize.Aside, lines: true);
        if (shown != text)
            DataObject.AddCopyingHandler(box, (_, e) =>
            {
                string plain = Core.Hangul.Unjoin(box.SelectedText);
                e.DataObject.SetData(DataFormats.UnicodeText, plain);
                e.DataObject.SetData(DataFormats.Text, plain);
            });
        box.IsReadOnly = true;
        box.Foreground = Theme.P.TextDim;
        box.VerticalAlignment = VerticalAlignment.Top;
        TextBlock.SetLineHeight(box, 20);
        return box;
    }

    /// Two buttons side by side at the foot, the second twice as important.
    public static UIElement Two(FrameworkElement first, FrameworkElement second)
    {
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(3, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(8) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4, GridUnitType.Star) });
        g.Children.Add(first);
        SetColumn(second, 2);
        g.Children.Add(second);
        return g;
    }
}
