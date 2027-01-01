using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Bloom.Ui.Board;

/// One keyboard stop for the choices at the head of the board list or chat column.
internal sealed class BoardWordSwitch : Decorator, IStyled
{
    /// The words are a head's in either place. Half of the room between two takes the click on either side of a word.
    private const double WordSize = TextSize.Aside, WordGap = 16, Tall = 26;

    private readonly StackPanel bare;
    private readonly ChoicePlate plate = new();
    private SmoothBorder? chosen;
    private bool travel;
    private readonly List<(string Key, TextBlock Words, SmoothBorder Face)> words = [];
    private string value;

    public BoardWordSwitch(IReadOnlyList<(string Key, string Words)> choices, string value)
    {
        this.value = value;
        VerticalAlignment = VerticalAlignment.Center;
        HorizontalAlignment = HorizontalAlignment.Left;
        bare = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(2) };
        foreach (var (key, label) in choices)
        {
            Action pick = () => Pick(key);
            var text = Theme.Label(label, WordSize, Theme.P.TextDim, inBorder: true);
            if (text is InkText ink) ink.TieDown = true;
            text.TextAlignment = TextAlignment.Center;
            text.MinWidth = Math.Ceiling(TextWidth.Of(label, WordSize, Theme.Medium));
            var face = new InvokeBorder(pick)
            {
                Role = () => Radii.Control(Tall),
                Height = Tall,
                Padding = new Thickness(WordGap / 2, 0, WordGap / 2, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                IsOn = () => key == this.value,
                Child = text,
            };
            AutomationProperties.SetName(face, label);
            ButtonPress.On(face, over =>
            {
                if (key != this.value) face.Background = over ? Theme.P.Hover : Brushes.Transparent;
            });
            face.TakePointer();
            WindowChrome.SetIsHitTestVisibleInChrome(face, true);
            face.TakeKeyboard();
            words.Add((key, text, face));
            bare.Children.Add(face);
        }
        Child = bare;
        Paint();
    }

    public string Value => value;

    /// The user pressed a word that was not the chosen one.
    public event Action<string>? Picked;

    public void Set(string next)
    {
        if (next == value) return;
        string was = value;
        value = next;
        travel = IsVisible && Motion.ByPointer;
        Paint();
        foreach (var (key, _, face) in words)
            if (key == was || key == next) InvokeBorder.Toggled(face, key == next);
    }

    public void Restyle()
    {
        travel = false;
        Paint();
    }

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        var p = Theme.P;
        dc.DrawGeometry(p.SegWell, null, SmoothBorder.Shape(new Rect(RenderSize), Radii.Control(Tall + 4)));
        plate.Draw(dc, this, chosen, p.ContrastTheme ? p.Main : p.SegOn, travel);
    }

    private void Pick(string key)
    {
        if (key == value) return;
        Set(key);
        Picked?.Invoke(key);
    }

    /// ← → move the choice between the words.
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        int next = WordStops.Next(e, words.FindIndex(w => w.Key == value), words.Count);
        if (next >= 0) Pick(words[next].Key);
    }

    private void Paint()
    {
        bool keyboard = bare.IsKeyboardFocusWithin;
        chosen = null;
        foreach (var (key, text, face) in words)
        {
            bool on = key == value;
            if (on) chosen = face;
            WordStops.Put(face, on, keyboard);
            face.Background = !on && face.IsMouseOver ? Theme.P.Hover : Brushes.Transparent;
            text.FontWeight = on ? Theme.Medium : Theme.Regular;
            text.Foreground = on ? (Theme.P.ContrastTheme ? Theme.P.MainInk : Theme.P.Text) : Theme.P.TextDim;
            AutomationProperties.SetItemStatus(face, on ? Tr("선택됨", "Selected") : "");
        }
        InvalidateVisual();
    }
}
