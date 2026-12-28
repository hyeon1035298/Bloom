using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Bloom.Ui;

/// A few words over the foot of a window that go by themselves after a moment, optionally with one action.
internal sealed class ToastCard : SmoothBorder
{
    private const double WordsSize = 12.5;

    /// How long the words stay and how long they take to go, together the same where nothing fades.
    private const double StaysMs = 1300, UnfadedMs = 1500;
    private readonly ToastMotion motion = new();
    private readonly DispatcherTimer timer = new();

    private readonly TextBlock words = Theme.T("", WordsSize, Theme.P.Text, ellipsis: false);

    public ToastCard()
    {
        words.TextWrapping = TextWrapping.Wrap;
        words.LineHeight = 18;
        words.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        MinHeight = 36;
        Padding = new Thickness(14, 8, 14, 8);
        Child = words;
        Look = FloatCard.Toast;
        BorderThickness = new Thickness(1);
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Bottom);
        Visibility = Visibility.Collapsed;
        IsHitTestVisible = false;
        timer.Tick += (_, _) =>
        {
            timer.Stop();
            motion.Leave(this, TakeOff);
        };
        IsVisibleChanged += (_, _) =>
        {
            if (!IsVisible && timer.IsEnabled) TakeOff();
        };
        Radii.Fit(this); // a long message wraps
    }

    public string Words => words.Text;

    public void Say(string said)
    {
        Hold(said);
        Announcements.Say(words, said, "toast");
        motion.Enter(this);
        timer.Interval = TimeSpan.FromMilliseconds(Motion.Fades ? StaysMs : UnfadedMs);
        timer.Start();
    }

    public void Say(string said, string label, Action run, TimeSpan duration)
    {
        Hold(said);
        var button = HeadChip.Make(label, run);
        button.Margin = new Thickness(12, 0, 0, 0);
        var row = new DockPanel();
        DockPanel.SetDock(button, Dock.Right);
        row.Children.Add(button);
        Child = null;
        words.VerticalAlignment = VerticalAlignment.Center;
        row.Children.Add(words);
        Child = row;
        IsHitTestVisible = true;
        Announcements.Say(words, said + ", " + label, "toast");
        motion.Enter(this);
        timer.Interval = duration;
        timer.Start();
    }

    private void DropAction()
    {
        if (Child is not DockPanel row) return;
        row.Children.Remove(words);
        words.ClearValue(VerticalAlignmentProperty);
        Child = words;
        IsHitTestVisible = false;
    }

    /// Words that stay until TakeOff (the note editor times its own messages).
    public void Hold(string said)
    {
        DropAction();
        words.Text = said;
        timer.Stop();
        motion.Stop();
        Opacity = 1;
        Visibility = Visibility.Visible;
    }

    public void TakeOff()
    {
        timer.Stop();
        motion.Stop();
        Visibility = Visibility.Collapsed;
        DropAction();
    }
}
