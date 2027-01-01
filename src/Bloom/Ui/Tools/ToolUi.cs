using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloom.Ui;

/// The pieces the tools are made of: a field with a placeholder, a row that lights up under the mouse, a small glyph
/// button, a list that scrolls, and how long ago something was.
internal static class ToolUi
{
    /// A one-line field in a soft well, its placeholder showing while it is empty.
    /// `enter`: a ↵ key cap at the field's end that does what Enter does. `look`: the palette of a ground of its own.
    public static (FrameworkElement view, TextBox box) Field(string placeholder, double size = TextSize.Row, Action? enter = null, Palette? look = null)
    {
        look ??= Theme.P;
        var (g, box, _) = Bare(placeholder, size, look);
        if (enter is not null)
        {
            var key = Keys.Cap(Keys.Enter);
            key.Margin = new Thickness(0);
            var cap = new InvokeBorder(enter) { Child = key, Margin = new Thickness(6, 0, 0, 0), ToolTip = "Enter", MinWidth = 24, MinHeight = 24, Background = Brushes.Transparent };
            AutomationProperties.SetAcceleratorKey(cap, "Enter");
            cap.TakePointer();
            cap.TakeKeyboard();
            Grid.SetColumn(cap, 1);
            g.Children.Add(cap);
        }
        var well = new SmoothBorder { Background = look.Well, Role = () => Radii.Control(32), Padding = new Thickness(10, 7, 10, 8), Child = g, Cursor = Cursors.IBeam };
        well.MouseLeftButtonDown += (_, _) => box.Focus();
        return (well, box);
    }

    /// The field without its well, for a line that lies on the tool itself. What stands after it goes in the second column.
    public static (Grid view, TextBox box, TextBlock hint) Bare(string placeholder, double size, Palette look)
    {
        var box = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = size,
            Foreground = look.Text,
            CaretBrush = look.Accent,
            SelectionBrush = look.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Template = Launcher.BareTextBox(),
        };
        var hint = Theme.T(placeholder, size, look.TextFaint);
        AutomationProperties.SetName(box, placeholder);
        hint.IsHitTestVisible = false;
        hint.Margin = new Thickness(2, 0, 0, 0);
        box.TextChanged += (_, _) => hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        var g = new Grid();
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        g.Children.Add(hint);
        g.Children.Add(box);
        return (g, box, hint);
    }

    /// A list row: lights up under the mouse, `click` on a left click. `look`: the palette of a ground of its own.
    /// `chosen`: it is the one that is on, and has a plate.
    public static SmoothBorder Row(UIElement content, Action? click, string? name = null, Palette? look = null, bool chosen = false)
    {
        look ??= Theme.P;
        Brush rest = chosen ? look.Selected : Brushes.Transparent;
        var row = click is null ? new SmoothBorder() : new InvokeBorder(click);
        row.Role = () => Radii.Row;
        row.Padding = RowPad;
        row.Background = rest;
        row.Child = content;
        if (!chosen) row.MouseEnter += (_, _) => row.Background = look.Hover;
        row.MouseLeave += (_, _) => row.Background = rest;
        if (row is InvokeBorder button)
        {
            AutomationProperties.SetName(button, name ?? "");
            button.TakePointer();
            button.TakeKeyboard();
        }
        return row;
    }

    /// Round a row's content.
    private static readonly Thickness RowPad = new(10, 7, 8, 8);

    /// A small glyph button (a row's pin or delete, a head's new or back).
    public static SmoothBorder Button(char glyph, string tip, Action click, Brush? color = null)
    {
        var button = new InvokeBorder(click);
        Button(button, glyph, tip, click, color);
        button.TakeKeyboard();
        return button;
    }

    /// Button made on `b` (an InvokeBorder for a button UI Automation sees as one).
    public static SmoothBorder Button(SmoothBorder b, char glyph, string tip, Action click, Brush? color = null)
    {
        b.Width = b.Height = 28;
        b.Role = () => Radii.Control(28);
        b.Background = Brushes.Transparent;
        b.Cursor = Cursors.Hand;
        b.ToolTip = tip;
        b.VerticalAlignment = VerticalAlignment.Center;
        b.Child = Theme.Glyph(glyph, 13, color ?? Theme.P.TextDim);
        ButtonPress.On(b, over => b.Background = over ? Theme.P.Hover : Brushes.Transparent).Click = click;
        return b;
    }

    /// A glyph button with a line round it: the one step of its line that is meant to be found first.
    public static SmoothBorder Outlined(SmoothBorder b)
    {
        b.BorderThickness = new Thickness(1);
        b.BorderBrush = Theme.P.Edge;
        return b;
    }

    /// A text button for a tool's foot ("켜기", "모두 지우기"); `quiet`: a tile, a step from whatever it lies on.
    public static SmoothBorder TextButton(string text, Action click, bool quiet = false)
    {
        var b = new InvokeBorder(click)
        {
            Role = () => Radii.Control(ActionButton.SmallHeight),
            Height = ActionButton.SmallHeight,
            Padding = new Thickness(13, 0, 13, 0),
            Cursor = Cursors.Hand,
            Child = Theme.Label(text, 13, Theme.P.Text, ellipsis: true, inBorder: true),
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(b, text);
        b.TakeKeyboard();
        if (quiet) ButtonLook.Quiet(b);
        else ButtonLook.Apply(b);
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    /// A list that scrolls with Bloom's thin thumb.
    public static ScrollViewer Scroll(UIElement content) => new()
    {
        Content = content,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Template = Launcher.ThinScroll(),
        Focusable = false,
    };

    /// Round what a tool says over its foot (ToastCard).
    public static readonly Thickness ToastRoom = new(12, 0, 12, 12);

    /// Normally only the list moves. If a narrow or short window leaves less than one row,
    /// the controls above it scroll too, so both the last button and the list stay reachable.
    public static ScrollViewer WithList(FrameworkElement controls, FrameworkElement list)
    {
        var page = Scroll(new StackPanel { Children = { controls, list } });
        void Fit() => list.MaxHeight = Math.Max(68, page.ActualHeight - controls.ActualHeight);
        page.SizeChanged += (_, _) => Fit();
        controls.SizeChanged += (_, _) => Fit();
        return page;
    }

    /// "방금", "5분 전", "오후 3:12", "10월 7일".
    public static string Ago(DateTime at) => Core.TimeWords.Ago(at, DateTime.Now, clock: true);

    /// The finest step Ago shows: what it wrote can be out of date this long after.
    public static readonly TimeSpan AgoStep = TimeSpan.FromMinutes(1);

    // each view's check of its Ago lines (AgoWhenShown), found by the view once an opening is over (AgoAfterOpening); a
    // view that is let go takes its check with it
    private static readonly ConditionalWeakTable<FrameworkElement, Action> agoChecks = new();

    /// A docked tool hides with the launcher and shows again as it was: once the opening that showed `view` again is on
    /// screen (AgoAfterOpening), `refresh` writes its Ago lines again when they were written at least AgoStep before
    /// (`written`; null: none shown). Nothing runs on the way to showing: rows built then hold the opening back by
    /// their own time.
    public static void AgoWhenShown(FrameworkElement view, Func<DateTime?> written, Action refresh) =>
        agoChecks.Add(view, () =>
        {
            if (view.IsVisible && written() is { } at && DateTime.Now - at >= AgoStep) refresh();
        });

    /// The opening that showed `view` again is over: its Ago lines are looked at behind what the launcher itself left
    /// for then (Background). A view with none (AgoWhenShown not asked) is left alone.
    public static void AgoAfterOpening(FrameworkElement view)
    {
        if (agoChecks.TryGetValue(view, out var check)) view.Dispatcher.BeginInvoke(check, DispatcherPriority.Background);
    }
}
