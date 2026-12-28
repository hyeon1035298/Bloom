using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Over the ask line: what the AI answered last (one line, or a few when it said more), the step under way while it
/// works on the words sent, and the key that opens the job's 작업 기록. Only that key while there is nothing to say.
internal sealed class StudioAnswer : SmoothBorder
{
    private const double Least = 32, MostLines = 5, TextSize = 13.5, LineHeight = 20;

    private readonly TextBlock words = Theme.T("", TextSize, Theme.P.Text, Theme.Regular, false);
    private readonly TextBlock clock = Theme.T("", 12, Theme.P.TextFaint, Theme.Regular, false);
    private readonly ContentControl lead = new() { Focusable = false, VerticalAlignment = VerticalAlignment.Center };
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromSeconds(1) };
    private readonly MinimizedWatch window;
    private readonly Action history;
    private LabChat? chat;
    private LabStep? step;
    private bool answering;

    /// `history` opens or closes 작업 기록.
    public StudioAnswer(Action history)
    {
        this.history = history;
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Bottom;
        MinHeight = Least;
        MaxWidth = StudioAskBar.MaxLine - 20;
        Radii.Fit(this);
        Look = b => b.Background = Theme.P.Popup;
        BorderBrush = Theme.P.CardLine;
        BorderThickness = new Thickness(1);
        Padding = new Thickness(5, 0, 5, 0);
        words.TextWrapping = TextWrapping.Wrap;
        words.TextTrimming = TextTrimming.CharacterEllipsis;
        words.LineHeight = LineHeight;
        words.MaxHeight = MostLines * LineHeight;
        var key = StudioLook.Key(G.History, Tr("작업 기록", "Job history"), _ => history(), 26);
        var row = new DockPanel();
        DockPanel.SetDock(key, Dock.Right);
        row.Children.Add(key);
        row.Children.Add(lead);
        DockPanel.SetDock(clock, Dock.Right);
        row.Children.Add(clock);
        row.Children.Add(words);
        Child = row;
        tick.Tick += (_, _) => Clock();
        window = new MinimizedWatch(this, Tick);
        IsVisibleChanged += (_, _) => Tick();
    }

    /// The chat of the job on screen; `asked`: the AI is answering the ask line's words (a job's own run shows its steps
    /// at the side instead).
    public void Show(LabSession? s, bool asked)
    {
        var next = s is null ? null : LabChat.Of(s);
        if (!ReferenceEquals(chat, next))
        {
            if (chat is not null) chat.Changed -= Paint;
            chat = next;
            if (chat is not null) chat.Changed += Paint;
            model = s?.Ai.Model;
        }
        answering = asked;
        Paint();
    }

    private string? model;

    private void Paint()
    {
        var entries = chat?.Entries;
        step = null;
        if (entries is null or { Count: 0 })
        {
            Visibility = Visibility.Collapsed;
            Tick();
            return;
        }
        Visibility = Visibility.Visible;
        var last = entries[^1];
        if (answering && entries.LastOrDefault(e => chat!.Live(e) is not null) is { } running)
        {
            step = chat!.Live(running);
            lead.Content = new WorkRing(13, 2, Theme.P.Text);
            words.Text = running.Name;
            Say(true);
            Clock();
        }
        else if (last.Kind == LabChatEntry.ReplyKind)
        {
            bool failed = last.Error is not null;
            lead.Content = failed ? Theme.Glyph(G.Warning, 13, Theme.P.Warn) : UsageLogo.Of(ChatWindow.ProviderLogo(Ai.AiModels.Normalize(model ?? "")), 14);
            words.Text = Core.Hangul.KeepAll((last.Error ?? last.Text).Trim());
            Say(true);
            clock.Text = "";
        }
        else Say(false);
        Tick();
    }

    /// With words, or only the key.
    private void Say(bool on)
    {
        words.Visibility = lead.Visibility = clock.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
        lead.Margin = new Thickness(9, 0, 9, 0);
        words.Margin = new Thickness(0, 6, 6, 6);
    }

    private void Tick() => tick.IsEnabled = step is not null && IsVisible && !window.Minimized;

    private void Clock()
    {
        if (step is not { } s) return;
        clock.Margin = new Thickness(4, 0, 6, 0);
        clock.Text = LabClock.Of(DateTime.UtcNow - s.Entry.At);
        if (s.Read(int.MaxValue, int.MaxValue).Status is { Length: > 0 } now) words.Text = now;
    }
}
