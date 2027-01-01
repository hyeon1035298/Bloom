using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Bloom.Ui.Board;

/// What was just done in a few words, with 되돌리기 where it can be taken back: over the board's foot (the AI's changes, a
/// file written) and at the end of the board list (a board deleted). It goes by itself, and waits while the pointer or the
/// keyboard is on it.
internal sealed class BoardToast : SmoothBorder, IDisposable
{
    /// How long words with a button stay, and words alone.
    public static readonly TimeSpan Stay = TimeSpan.FromSeconds(10), WordsStay = TimeSpan.FromSeconds(4);

    private const double WordsSize = TextSize.Aside, WordsLine = 18, WidthMost = 480, PictureWidth = 48, PictureHeight = 31;

    private readonly SmoothBorder thumb = new() { Role = () => Radii.Key, Width = PictureWidth, Height = PictureHeight, Margin = new Thickness(0, 0, 10, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly TextBlock words = Theme.T("", WordsSize, Theme.P.Text);
    private readonly SmoothBorder undoButton;
    private readonly DispatcherTimer timer = new();
    private readonly ToastMotion motion = new();
    private Action? undo;

    public BoardToast()
    {
        words.TextWrapping = TextWrapping.Wrap;
        words.LineHeight = WordsLine;
        words.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
        words.MaxHeight = WordsLine * 2;
        undoButton = BoardPanelKit.TextButton(Tr("되돌리기", "Undo"), Undo);
        undoButton.Margin = new Thickness(12, 0, 0, 0);

        var row = new DockPanel();
        DockPanel.SetDock(thumb, Dock.Left);
        DockPanel.SetDock(undoButton, Dock.Right);
        row.Children.Add(thumb);
        row.Children.Add(undoButton);
        row.Children.Add(words);
        Child = row;

        MinHeight = 36;
        MaxWidth = WidthMost;
        BorderThickness = new Thickness(1);
        Look = FloatCard.Toast;
        Radii.Fit(this); // a long message wraps
        (HorizontalAlignment, VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Bottom);
        Visibility = Visibility.Collapsed;
        timer.Tick += (_, _) => Leave();
        MouseEnter += (_, _) => timer.Stop();
        MouseLeave += (_, _) => Wait();
        IsKeyboardFocusWithinChanged += (_, _) => Wait();
    }

    /// `takeBack`: what 되돌리기 does; null shows no button. `picture` stands before the words. `stay`: another time than
    /// the usual one.
    public void Show(string message, Action? takeBack = null, Brush? picture = null, TimeSpan? stay = null)
    {
        words.Text = message;
        words.ToolTip = picture is null ? null : message; // a board's name may be longer than two lines
        undo = takeBack;
        thumb.Background = picture;
        thumb.Visibility = picture is null ? Visibility.Collapsed : Visibility.Visible;
        undoButton.Visibility = takeBack is null ? Visibility.Collapsed : Visibility.Visible;
        double end = takeBack is null ? 14 : 4, rim = takeBack is null && picture is null ? 8 : 4;
        Padding = new Thickness(picture is null ? 14 : 5, rim, end, rim);
        Visibility = Visibility.Visible;
        IsHitTestVisible = true;
        motion.Enter(this);
        Announcements.Say(words, message, "toast");
        timer.Interval = stay ?? (takeBack is null ? WordsStay : Stay);
        Wait();
    }

    /// Off at once: what it offered is taken, or its window closes.
    public void Close()
    {
        timer.Stop();
        motion.Stop();
        undo = null;
        Visibility = Visibility.Collapsed;
    }

    public void Dispose() => Close();

    /// 되돌리기 (QA, tests too).
    internal void Undo()
    {
        var run = undo;
        Close();
        run?.Invoke();
    }

    /// Its time begins, or begins again once nothing is on it.
    private void Wait()
    {
        timer.Stop();
        if (Visibility == Visibility.Visible && IsHitTestVisible && !IsMouseOver && !IsKeyboardFocusWithin) timer.Start();
    }

    private void Leave()
    {
        timer.Stop();
        undo = null;
        IsHitTestVisible = false;
        motion.Leave(this, () => Visibility = Visibility.Collapsed);
    }
}
