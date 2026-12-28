using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Bloom.Ui;

/// How a window's button looks: plain, the accent (the window's primary step), or the red of a step that can't be undone.
internal enum ButtonTone
{
    Plain,
    Accent,
    Danger,
}

/// A window's own button (처음 설정's 이전 · 다음, 바뀐 점's 확인): the primary one in the accent, the other a plain button.
/// Keyed: a taller one that carries its shortcut, over what the launcher shows of a chosen thing.
internal static class ActionButton
{
    public const double SmallHeight = 30, StepHeight = 36, StepSize = 14, KeyedHeight = StepHeight;
    public const double Gap = 8;

    private static readonly Thickness SmallPad = new(13, 0, 13, 0), StepPad = new(18, 0, 18, 0);

    /// Keep the step's purpose with it: Line never has to guess from its words or its current brush.
    private sealed class Face(Action click, ButtonTone tone) : InvokeBorder(click)
    {
        public ButtonTone Tone { get; } = tone;
    }

    public static SmoothBorder Make(string label, bool primary, Action click) => Make(label, primary ? ButtonTone.Accent : ButtonTone.Plain, click);

    /// The accent button drawn from a fixed palette instead of the theme's (the tutorial's dark first page).
    public static SmoothBorder Step(string label, Action click, Palette look) => Make(label, ButtonTone.Accent, click, look, true);

    /// A compact primary step with its glyph, on a surface with its own palette.
    public static InvokeBorder Primary(string label, char glyph, Action click, Palette look)
    {
        var icon = Theme.Glyph(glyph, 12, look.MainInk);
        icon.Margin = new Thickness(0, 0, 6, 0);
        var words = Theme.Label(label, 13, look.MainInk, Theme.Semi, inBorder: true);
        var button = KeyedBox(label, click, icon, words, ButtonTone.Accent, compact: true);
        ButtonLook.Primary(button, look);
        button.TakePointer();
        button.TakeKeyboard();
        return button;
    }

    public static SmoothBorder Make(string label, ButtonTone tone, Action click) => Make(label, tone, click, Theme.P, false);

    /// A plain button on a surface with its own palette.
    public static SmoothBorder Make(string label, Action click, Palette look) => Make(label, ButtonTone.Plain, click, look, false);

    /// The next step of a card or window, without a key.
    public static SmoothBorder Step(string label, Action click, ButtonTone tone = ButtonTone.Accent) => Make(label, tone, click, Theme.P, true);

    private static SmoothBorder Make(string label, ButtonTone tone, Action click, Palette look, bool step)
    {
        var ink = tone switch { ButtonTone.Accent => look.MainInk, ButtonTone.Danger => look.DangerInk, _ => look.Text };
        var name = Theme.Label(label, step ? StepSize : 13, ink, tone == ButtonTone.Accent ? Theme.Semi : Theme.Regular, inBorder: true);
        name.HorizontalAlignment = HorizontalAlignment.Center;
        var b = new Face(click, tone)
        {
            Child = name,
            Role = () => Radii.Control(step ? StepHeight : SmallHeight),
            Height = step ? StepHeight : SmallHeight,
            MinWidth = step ? 76 : 0,
            Padding = step ? StepPad : SmallPad,
            Margin = step ? default : new Thickness(Gap, 0, 0, 0),
        };
        AutomationProperties.SetName(b, label);
        switch (tone)
        {
            case ButtonTone.Accent:
            case ButtonTone.Danger:
                ButtonLook.Primary(b, look, tone == ButtonTone.Danger);
                break;
            default:
                ButtonLook.Apply(b, look);
                break;
        }
        b.TakePointer();
        return b;
    }

    /// A destructive answer beside a safer one: red words on a plain button, so that the eye is not drawn to it first.
    public static SmoothBorder RedWords(SmoothBorder danger)
    {
        ButtonLook.Apply(danger);
        ((TextBlock)danger.Child).Foreground = Theme.P.Danger;
        return danger;
    }

    /// The one main step of what is shown (열기, 복사하기): the accent, its key at the left. The foot of a picker
    /// takes the compact size. No margin of its own.
    public static SmoothBorder Primary(string label, string keys, Action click, bool compact = false)
    {
        var caps = Keys.Caps(keys, KeyTone.OnAccent);
        caps.Margin = new Thickness(-Keys.Gap, 0, Gap, 0);
        var words = Theme.Label(label, compact ? 13 : StepSize, Theme.P.MainInk, Theme.Semi, inBorder: true);
        var b = KeyedBox(label, click, caps, words, ButtonTone.Accent, compact);
        AutomationProperties.SetAcceleratorKey(b, keys);
        ButtonLook.Primary(b, Theme.P);
        b.TakePointer();
        return b;
    }

    /// The step of one row among others (답하기 on a waiting job), `box` large, with no key: the row's own Enter is it. `main`:
    /// the one to take first, in the accent.
    public static SmoothBorder Step(string label, Size box, bool main, Action click)
    {
        var b = main ? Step(label, click) : Make(label, false, click);
        b.MinWidth = 0;
        b.Margin = b.Padding = default;
        (b.Width, b.Height, b.Role) = (box.Width, box.Height, () => Radii.Control(box.Height));
        return b;
    }

    /// A lesser step beside or under the main one: a flat tile, its key after the words (null: it has none).
    public static SmoothBorder Quiet(string label, string? keys, Action click)
    {
        var caps = keys is null ? null : Keys.Caps(keys, KeyTone.OnTile);
        if (caps is not null) caps.Margin = new Thickness(Gap - Keys.Gap, 0, 0, 0);
        var button = KeyedBox(label, click, Theme.Label(label, StepSize, Theme.P.Text, inBorder: true), caps);
        if (keys is not null) AutomationProperties.SetAcceleratorKey(button, keys);
        button.TakePointer();
        return ButtonLook.Quiet(button);
    }

    /// Quiet with no key, on the plane of a chosen thing.
    public static SmoothBorder OnPlane(string label, Action click)
    {
        var button = KeyedBox(label, click, Theme.Label(label, StepSize, Theme.P.Text, inBorder: true), null);
        button.TakePointer();
        return ButtonLook.OnPlane(button);
    }

    /// The button's shape with its words and its key: a button named by its words to a screen reader, whatever it holds.
    private static InvokeBorder KeyedBox(string label, Action click, UIElement first, UIElement? second, ButtonTone tone = ButtonTone.Plain, bool compact = false)
    {
        var both = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        both.Children.Add(first);
        if (second is not null) both.Children.Add(second);
        var b = new Face(click, tone)
        {
            Child = both,
            Role = () => Radii.Control(compact ? SmallHeight : KeyedHeight),
            Height = compact ? SmallHeight : KeyedHeight,
            MinWidth = compact ? 0 : 76,
            Padding = compact ? SmallPad : StepPad,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
        AutomationProperties.SetName(b, label);
        return b;
    }

    /// Destructive step on its own at the left, the others together at the right, main step last.
    public static DockPanel Line(params SmoothBorder[] steps)
    {
        var line = new DockPanel { LastChildFill = false };
        var right = new StepRows(right: true);
        foreach (var step in steps)
        {
            if (step is Face { Tone: ButtonTone.Danger })
            {
                step.Margin = new Thickness(0, 0, Gap, 0);
                DockPanel.SetDock(step, Dock.Left);
                line.Children.Add(step);
            }
            else if (step is not Face { Tone: ButtonTone.Accent }) Add(step);
        }
        foreach (var step in steps)
            if (step is Face { Tone: ButtonTone.Accent }) Add(step);
        DockPanel.SetDock(right, Dock.Right);
        line.Children.Add(right);
        return line;

        void Add(SmoothBorder step)
        {
            step.Margin = default;
            right.Children.Add(step);
        }
    }
}
