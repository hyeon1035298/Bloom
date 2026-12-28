using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The lab's top line, the window's handle to drag it by: 대화로, the job's name and its tool, what its screen has to do,
/// the canvas's zoom and 더보기, and the window's own buttons at its end.
internal sealed class StudioTop : DockPanel
{
    /// The window buttons at the line's end in from the window's edge, as in the conversation's head.
    private const double ButtonsEnd = 12;

    /// 대화로 in from the window's edge.
    private const double Start = 10;

    private readonly IStudioOwner owner;
    private readonly StudioName name;
    private readonly TextBlock tool = Theme.T("", 12.5, Theme.P.TextOnFrame, Theme.Regular, false);
    private readonly StackPanel tools = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly ContentControl buttons = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly StudioButton zoom;
    private readonly SmoothBorder more;
    private readonly TextBlock zoomText = Theme.T("", 13, Theme.P.TextDim, Theme.Regular, false);
    private LabSession? job;
    private StudioCanvas? canvas;

    public StudioTop(IStudioOwner owner)
    {
        this.owner = owner;
        Height = StudioLook.Top;
        LastChildFill = true;

        var back = new StackPanel { Orientation = Orientation.Horizontal };
        var chevron = Theme.Glyph(G.Left, 11, Theme.P.TextDim);
        chevron.Margin = new Thickness(0, 0, 8, 0);
        back.Children.Add(chevron);
        back.Children.Add(Theme.Label(Tr("대화로", "Chats"), 13.5, Theme.P.TextDim, inBorder: true));
        var key = ButtonLook.OnFrame(new StudioButton { Height = ActionButton.SmallHeight, Margin = new Thickness(Start, 0, 0, 0), Padding = new Thickness(13, 0, 13, 0), Role = () => Radii.Control(ActionButton.SmallHeight), Child = back, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr("대화로 돌아가기", "Back to chats") });
        Children.Add(StudioLook.Pressed(key, owner.BackToChats));
        Children.Add(StudioRule.Upright(18, new Thickness(9, 0, 16, 0)));

        SetDock(buttons, Dock.Right);
        Children.Add(buttons);
        more = StudioLook.Key(StudioLook.MoreGlyph, Tr("더보기", "More"), b =>
        {
            if (job is { } s) owner.Menu.Open(owner.JobActions(s, b), b);
        });
        ButtonLook.OnFrame(more);
        var zoomRow = new StackPanel { Orientation = Orientation.Horizontal };
        zoomRow.Children.Add(zoomText);
        var down = Theme.Glyph(G.Down, 8, Theme.P.TextFaint);
        down.Margin = new Thickness(7, 1, 0, 0);
        zoomRow.Children.Add(down);
        zoomRow.VerticalAlignment = VerticalAlignment.Center;
        zoom = ButtonLook.OnFrame(new StudioButton { Height = ActionButton.SmallHeight, Margin = new Thickness(6, 0, 6, 0), Padding = new Thickness(10, 0, 10, 0), Role = () => Radii.Control(ActionButton.SmallHeight), Child = zoomRow, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr("확대", "Zoom") });
        StudioLook.Pressed(zoom, OpenZooms);
        SetDock(tools, Dock.Right);
        Children.Add(tools);

        var words = CardWords.Title("", size: 21, line: 30);
        name = new StudioName(words);
        tool.Margin = new Thickness(11, 1, 12, 0);
        // the tool's name goes before the job's is cut
        var names = new Grid { HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        names.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        names.Children.Add(name);
        Grid.SetColumn(tool, 1);
        names.Children.Add(tool);
        words.ToolTip = null;
        Children.Add(names);

        // the line is the window's caption: what is pressed on it still takes clicks
        foreach (var c in new UIElement[] { key, tools, name }) WindowChrome.SetIsHitTestVisibleInChrome(c, true);
        name.IsHitTestVisible = false; // the name is only typed into, not pressed
    }

    /// What the top line's tools read, in order (QA).
    internal IEnumerable<string> Tools => tools.Children.OfType<FrameworkElement>().Select(t => t.Tag as string ?? t.ToolTip?.ToString() ?? "?");

    /// The window's buttons while the lab shows, at the line's end.
    public void Take(FrameworkElement? end)
    {
        buttons.Content = end;
        buttons.Margin = new Thickness(0, 0, end is null ? 0 : ButtonsEnd, 0);
    }

    /// `s` null: a page without a job of its own (`title` says which).
    public void Show(LabSession? s, string title, IReadOnlyList<FrameworkElement> keys, StudioCanvas? shown)
    {
        job = s;
        name.Words.Text = title;
        name.Words.ToolTip = title;
        tool.Text = s is null ? "" : LabKindText.Name(s.Kind);
        tools.Children.Clear();
        foreach (var k in keys)
        {
            if (k.Parent is Panel was) was.Children.Remove(k);
            if (k is StudioButton button) ButtonLook.OnFrame(button);
            k.Margin = new Thickness(6, 0, 0, 0);
            tools.Children.Add(k);
        }
        if (canvas is not null) canvas.ViewChanged -= PaintZoom;
        canvas = shown;
        if (canvas is not null)
        {
            canvas.ViewChanged += PaintZoom;
            tools.Children.Add(zoom);
            PaintZoom();
        }
        if (s is not null && !LabStore.Untouched(s))
        {
            more.Margin = new Thickness(canvas is null ? 6 : 0, 0, 8, 0);
            tools.Children.Add(more);
        }
        foreach (UIElement k in tools.Children) Restyles.PutBack(k); // the keys are kept while they are not shown
    }

    /// The name is typed into where it stands.
    public void Rename()
    {
        if (job is not { } s) return;
        name.IsHitTestVisible = true;
        name.Edit(s.Title, text => owner.Rename(s, text));
    }

    private void PaintZoom()
    {
        if (canvas is { } c) zoomText.Text = Percent(c.Zoom);
    }

    private static string Percent(double k) => Math.Round(k * 100).ToString(CultureInfo.InvariantCulture) + "%";

    private void OpenZooms()
    {
        if (canvas is not { } c) return;
        var items = new List<PickerItem> { new(Tr("화면에 맞추기", "Fit to view"), Run: c.Fit), PickerItem.Line };
        items.AddRange(StudioCanvas.Zooms.Select(k => new PickerItem(Percent(k), Checked: Math.Abs(c.Zoom - k) < 0.005, Run: () => c.ZoomTo(k))));
        owner.Picker.Open(items, zoom, above: false);
    }
}
