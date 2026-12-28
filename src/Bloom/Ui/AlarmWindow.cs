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
/// focus from what the user is doing), a sound every few seconds for half a minute, 알림 닫기 / 5분 뒤 다시.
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

        var title = CardWords.Title(e.Label, true, 14.5, 20);
        var kind = e.Repeat is { } repeat ? TimerWords.Schedule(repeat) : e.Kind == "timer" ? Tr("타이머 끝", "Timer Finished") : Tr("알림", "Reminder");
        var when = CardWords.Words(kind, Theme.P.TextDim, Timers.WhenText(e.DueAt));
        var head = new ChatStrip(ChatStrip.Tile(Theme.Glyph(G.Bell, 17, Theme.P.TileOff)), title, when) { MinHeight = ChatStrip.Seat };
        var snoozeKey = ActionButton.Make(Tr("5분 뒤 다시", "Snooze 5 min"), false, () =>
        {
            snooze(e);
            Close();
        });
        var dismiss = ActionButton.Make(Tr("알림 닫기", "Dismiss"), true, Close);
        var buttons = e.Repeat is null ? ActionButton.Line(snoozeKey, dismiss)
            : ActionButton.Line(ActionButton.Make(TimerWords.StopRepeat, false, () =>
            {
                Timers.Remove(e.Id);
                Close();
            }), snoozeKey, dismiss);
        buttons.Margin = new Thickness(0, 12, 0, 0);

        var body = new StackPanel();
        body.Children.Add(head);
        body.Children.Add(buttons);
        // the further room the glass card's shadow needs, the window moved back by as much so the card sits where it did
        double more = FloatCard.Extra(Room);
        var card = new SmoothBorder
        {
            Background = Theme.P.Solid,
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            Role = () => Radii.Panel,
            Padding = new Thickness(15), // 16 with the rim
            Width = 330,
            Margin = new Thickness(Room + more),
            Child = body,
        };
        FloatCard.Follow(card);
        Content = card;

        // Stacked alarms share a height. Give the third button room in languages where it would force a second row.
        if (e.Repeat is not null)
        {
            buttons.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            double inset = card.Padding.Left + card.BorderThickness.Left;
            card.Width = Math.Max(card.Width, Math.Ceiling(buttons.DesiredSize.Width) + 2 * inset + ActionButton.Gap);
        }

        int slot = TakeSlot(slots);
        Loaded += (_, _) =>
        {
            var wa = SystemParameters.WorkArea;
            Left = wa.Right - ActualWidth - 8 + more;
            Top = wa.Bottom - ActualHeight - 8 + more - slot * (ActualHeight - (2 * more) - 6);
        };
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this);
            UnseenCards.Add(this);
        };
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
}
