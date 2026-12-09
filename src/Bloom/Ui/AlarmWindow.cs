using System;
using System.Collections.Generic;
using System.IO;
using System.Media;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A timer or reminder that came due: a small card at the bottom right of the main screen (it doesn't take the
/// focus from what the user is doing), a sound every few seconds for half a minute, 끄기 / 5분 뒤 다시.
internal sealed class AlarmWindow : Window
{
    private static readonly HashSet<int> slots = new(); // the places the open cards stack in (0 at the bottom)

    /// The room round the card for its shadow (dip): the default style's.
    private const double Room = 10;
    private readonly DispatcherTimer ring = new() { Interval = TimeSpan.FromSeconds(4) };
    private int rings;

    public AlarmWindow(TimerEntry e, Action<TimerEntry> snooze, bool sound)
    {
        Title = Tr("Bloom 알림", "Bloom Reminder");
        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        ShowInTaskbar = false;
        Topmost = true;
        ShowActivated = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        AllowsTransparency = true;
        Background = System.Windows.Media.Brushes.Transparent;
        UseLayoutRounding = true;

        var title = Theme.T(e.Kind == "timer" ? Tr("타이머 끝", "Timer Finished") : Tr("알림", "Reminder"), 12, Theme.P.AccentText, Theme.Semi, false);
        var label = Theme.T(Hangul.KeepAll(e.Label), 15, Theme.P.Text, Theme.Medium);
        label.MaxWidth = 300;
        label.TextWrapping = TextWrapping.Wrap;
        label.Margin = new Thickness(0, 4, 0, 2);
        var when = Theme.T(Timers.WhenText(e.DueAt), 11.5, Theme.P.TextFaint, Theme.Regular, false);
        var text = new StackPanel();
        text.Children.Add(title);
        text.Children.Add(label);
        text.Children.Add(when);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 12, 0, 0) };
        buttons.Children.Add(Button(Tr("5분 뒤 다시", "Snooze 5 min"), false, () =>
        {
            snooze(e);
            Close();
        }));
        buttons.Children.Add(Button(Tr("끄기", "Turn off"), true, Close));

        var head = new Grid();
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var icon = Icons.Tile(e.Kind == "timer" ? G.Stopwatch : G.Calendar, true, 34);
        icon.VerticalAlignment = VerticalAlignment.Top;
        icon.Margin = new Thickness(0, 2, 12, 0);
        head.Children.Add(icon);
        Grid.SetColumn(text, 1);
        head.Children.Add(text);

        var body = new StackPanel();
        body.Children.Add(head);
        body.Children.Add(buttons);
        // the further room the glass card's shadow needs, the window moved back by as much so the card sits where it did
        double more = DewCard.Extra(Room);
        var card = new SmoothBorder
        {
            Background = Theme.P.Solid,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Window(14),
            Padding = new Thickness(16, 14, 14, 12),
            MinWidth = 300,
            Margin = new Thickness(Room + more),
            Child = body,
        };
        DewCard.Follow(card);
        Content = card;

        int slot = TakeSlot(slots);
        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 8 + more;
            Top = wa.Bottom - ActualHeight - 8 + more - slot * (ActualHeight - (2 * more) - 6);
        };
        SourceInitialized += (_, _) => Glass.ToolWindow(this);
        KeyDown += (_, k) =>
        {
            if (k.Key is Key.Escape or Key.Enter) Close();
        };
        Closed += (_, _) =>
        {
            ring.Stop();
            slots.Remove(slot);
        };
        if (sound)
        {
            ring.Tick += (_, _) =>
            {
                if (++rings > 7) ring.Stop();
                else Chime();
            };
            Loaded += (_, _) =>
            {
                Chime();
                ring.Start();
            };
        }
    }

    /// The lowest place no open card holds, taken: a card closed under others leaves its place to the next one
    /// instead of the next one landing on a card still open.
    internal static int TakeSlot(ISet<int> taken)
    {
        int slot = 0;
        while (!taken.Add(slot)) slot++;
        return slot;
    }

    private static void Chime()
    {
        try
        {
            string wav = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Media\Alarm01.wav");
            if (File.Exists(wav)) new SoundPlayer(wav).Play();
            else SystemSounds.Asterisk.Play();
        }
        catch
        {
            // no sound device: the card still shows
        }
    }

    private static Border Button(string label, bool primary, Action click)
    {
        var b = new SmoothBorder
        {
            Child = Theme.T(label, 12.5, primary ? Theme.P.AccentInk : Theme.P.Text, Theme.Medium, false),
            Background = primary ? Theme.P.Accent : Theme.P.Key,
            Role = () => Radii.Control(7),
            Padding = new Thickness(12, 5, 12, 6),
            Margin = new Thickness(6, 0, 0, 0),
            Cursor = Cursors.Hand,
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }
}
