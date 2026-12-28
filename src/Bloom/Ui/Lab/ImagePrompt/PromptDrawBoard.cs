using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The dashed place on the canvas where the next picture comes: a press draws from the prompts, the line under it picks
/// who draws and from which form, and while it draws it says so with the time. It is laid over an artboard, so its
/// words shrink with a small one.
internal sealed class PromptDrawBoard : Grid
{
    public const string ChatGpt = "chatgpt", Claude = "claude";

    private const double Room = 226;

    private readonly PickerMenu picker;
    private readonly StackPanel words = new() { Width = Room };
    private readonly StudioButton ground = new() { Background = Brushes.Transparent, Role = () => Radii.Card };
    private readonly string label = Tr("이 프롬프트로 그리기", "Draw from this prompt");
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly MinimizedWatch window;
    private string engine = ImagePromptDrawer.WhyNot(ChatGpt) is null ? ChatGpt : Claude;
    private string? drawing, error;
    private TextBlock? clock;
    private DateTime began;

    public PromptDrawBoard(ILabHost host)
    {
        picker = host.Picker;
        Children.Add(ground);
        Children.Add(new StudioDashes());
        Children.Add(new Viewbox { Child = words, StretchDirection = StretchDirection.DownOnly, Margin = new Thickness(6), VerticalAlignment = VerticalAlignment.Center });
        StudioLook.Hovered(ground).Bind(() =>
        {
            if (drawing is null && ImagePromptDrawer.WhyNot(engine) is null) DrawRequested?.Invoke(engine);
        }, label);
        tick.Tick += (_, _) => Clock();
        window = new MinimizedWatch(this, Tick);
        IsVisibleChanged += (_, _) => Tick();
        Paint();
    }

    /// Draw with "chatgpt" or "claude".
    public event Action<string>? DrawRequested;

    /// Drawn from the layers' prompts, else from the one line.
    public bool FromLayers { get; private set; } = true;

    /// `text` says who draws now (null: nobody); `failed` why the last one ended early.
    public void Say(string? text, string? failed = null)
    {
        if (text is not null && drawing is null) began = DateTime.UtcNow;
        drawing = text;
        error = failed;
        Tick();
        Paint();
    }

    private void Paint()
    {
        words.Children.Clear();
        clock = null;
        string? why = drawing is null ? ImagePromptDrawer.WhyNot(engine) : null;
        ground.IsEnabled = drawing is null && why is null;
        if (drawing is not null)
        {
            words.Children.Add(new WorkRing(20, 2.5, Theme.P.Text) { HorizontalAlignment = HorizontalAlignment.Center });
            words.Children.Add(Line(drawing, 14, Theme.P.Text, Theme.Semi, 12));
            words.Children.Add(clock = Line("", 13, Theme.P.TextDim, Theme.Regular, 4));
            Clock();
            return;
        }
        // Only the engine picker takes a press of its own; the words belong to the button underneath.
        var pen = Theme.Glyph(G.Pen, 18, Theme.P.TextDim);
        pen.IsHitTestVisible = false;
        words.Children.Add(pen);
        words.Children.Add(Line(label, 14, why is null ? Theme.P.Text : Theme.P.TextFaint, Theme.Semi, 10));
        var by = new StackPanel { Orientation = Orientation.Horizontal };
        by.Children.Add(Theme.Label(engine == ChatGpt ? ImagePromptDrawer.ChatGptNote : ImagePromptDrawer.ClaudeNote, 13, Theme.P.TextDim, inBorder: true));
        if (!FromLayers) by.Children.Add(new Border { Margin = new Thickness(7, 0, 0, 0), Child = Theme.T(Tr("한 줄", "One line"), 13, Theme.P.TextFaint, Theme.Regular, false) });
        var down = Theme.Glyph(G.Down, 8, Theme.P.TextFaint);
        down.Margin = new Thickness(8, 1, 0, 0);
        by.Children.Add(down);
        var key = StudioLook.Hovered(new StudioButton { Height = 26, Role = () => Radii.Control(26), Padding = new Thickness(9, 0, 9, 0), Margin = new Thickness(0, 4, 0, 0), HorizontalAlignment = HorizontalAlignment.Center, Background = Brushes.Transparent, Child = by, ToolTip = Tr("그릴 AI와 프롬프트", "Who draws, and from which prompt") });
        words.Children.Add(StudioLook.Pressed(key, () => picker.Open(Choices(), key, above: false)));
        if (why is not null) words.Children.Add(Line(why, 12, Theme.P.TextFaint, Theme.Regular, 6));
        if (error is not null) words.Children.Add(Line(error, 12, Theme.P.Danger, Theme.Regular, 6));
    }

    private List<PickerItem> Choices()
    {
        PickerItem By(string key, string name) => new(name, ImagePromptDrawer.WhyNot(key), Checked: engine == key, Run: () =>
        {
            engine = key;
            error = null;
            Paint();
        });
        PickerItem From(bool layers, string name) => new(name, Checked: FromLayers == layers, Run: () =>
        {
            FromLayers = layers;
            Paint();
        });
        return
        [
            PickerItem.Section(Tr("그리는 AI", "Drawn by")),
            By(ChatGpt, ImagePromptDrawer.ChatGptNote),
            By(Claude, ImagePromptDrawer.ClaudeNote),
            PickerItem.Section(Tr("프롬프트", "Prompt")),
            From(true, Tr("레이어", "Layers")),
            From(false, Tr("한 줄", "One line")),
        ];
    }

    private void Tick() => tick.IsEnabled = drawing is not null && IsVisible && !window.Minimized;

    private void Clock()
    {
        if (clock is not null) clock.Text = LabClock.Of(DateTime.UtcNow - began);
    }

    private static TextBlock Line(string text, double size, Brush ink, FontWeight weight, double above)
    {
        var t = Theme.T(Core.Hangul.KeepAll(text), size, ink, weight, false);
        t.IsHitTestVisible = false;
        t.TextWrapping = TextWrapping.Wrap;
        t.TextAlignment = TextAlignment.Center;
        t.HorizontalAlignment = HorizontalAlignment.Center;
        t.Margin = new Thickness(0, above, 0, 0);
        return t;
    }
}
