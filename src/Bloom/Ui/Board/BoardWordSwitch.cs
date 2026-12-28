using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;

namespace Bloom.Ui.Board;

/// The switch at the head of the window's side (보드 목록 | 목차) and of its chat column (AI | 팀원): bare words side by
/// side, the chosen one bold in the text's full ink and the others faint.
internal sealed class BoardWordSwitch : Decorator, IStyled
{
    /// The words are a head's in either place. Half of the room between two takes the click on either side of a word.
    private const double WordSize = 14, WordGap = 16, Tall = 30;

    private readonly StackPanel bare;
    private readonly List<(string Key, TextBlock Words, SmoothBorder Face)> words = [];
    private string value;

    public BoardWordSwitch(IReadOnlyList<(string Key, string Words)> choices, string value)
    {
        this.value = value;
        VerticalAlignment = VerticalAlignment.Center;
        bare = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(-WordGap / 2, 0, 0, 0) };
        foreach (var (key, label) in choices)
        {
            Action pick = () => Pick(key);
            var text = Theme.T(label, WordSize, Theme.P.TextFaint, ellipsis: false);
            text.MinWidth = Math.Ceiling(TextWidth.Of(label, WordSize, Theme.Semi)); // nothing moves when it turns bold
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
            face.MouseEnter += (_, _) => Paint();
            face.MouseLeave += (_, _) => Paint();
            face.MouseLeftButtonUp += (_, e) =>
            {
                pick();
                e.Handled = true;
            };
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
        Paint();
        foreach (var (key, _, face) in words)
            if (key == was || key == next) InvokeBorder.Toggled(face, key == next);
    }

    public void Restyle() => Paint();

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
        foreach (var (key, text, face) in words)
        {
            bool on = key == value;
            WordStops.Put(face, on, keyboard);
            text.FontWeight = on ? Theme.Semi : Theme.Regular;
            text.Foreground = on ? Theme.P.Text : face.IsMouseOver ? Theme.P.TextDim : Theme.P.TextFaint;
            AutomationProperties.SetItemStatus(face, on ? Tr("선택됨", "Selected") : "");
        }
    }
}
