using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// The composer's send key: a key with an arrow, quiet while there is nothing to send. While an answer is being made that a
/// press would stop, the small one shows a square in the arrow's place and the large one grows into a button that says 답변 중지.
internal sealed class SendKey : SmoothBorder
{
    /// The large key, and the small one of the chat window's composer.
    public const double Side = 36, Small = 28;

    private const double Arrow = 16, SmallArrow = 14, Square = 11, SmallSquare = 9, SquareCorner = 2.5, Words = 14, Gap = 9;

    /// Segoe Fluent's "Up" arrow.
    private const char SendArrow = '\uE74A';

    private readonly TextBlock arrow, says = Theme.Label(Tr("답변 중지", "Stop generating"), Words, Theme.P.Text, Theme.Regular, inBorder: true);
    private readonly SmoothBorder square;
    private readonly StackPanel stop = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly double side;
    private bool stops, ready = true;

    private readonly Action? invoke;

    /// With no action this is only the face inside another button, not a second keyboard or reader target.
    public SendKey(Action? press = null, double side = Side)
    {
        this.side = side;
        bool small = side < Side;
        arrow = Theme.Glyph(SendArrow, small ? SmallArrow : Arrow, Theme.P.MainInk);
        double box = small ? SmallSquare : Square;
        square = new SmoothBorder { Width = box, Height = box, CornerRadius = new CornerRadius(SquareCorner), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, small ? 0 : Gap, 0) };
        Height = side;
        Role = () => Radii.Control(side);
        Cursor = Cursors.Hand;
        VerticalAlignment = VerticalAlignment.Center;
        stop.Children.Add(square);
        if (!small) stop.Children.Add(says);
        Look = _ => Show();
        if (press is null)
        {
            IsHitTestVisible = false;
            return;
        }
        invoke = press;
        TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2));
        TutorialParts.Keys(this, press, enter: true);
        ButtonPress.On(this, _ => Paint()).Click = press;
    }

    protected override AutomationPeer? OnCreateAutomationPeer() => invoke is null ? null : new InvokeBorder.Peer(this, invoke);

    /// A press stops the answer rather than sending what is typed.
    public bool Stops
    {
        get => stops;
        set
        {
            if (stops == value) return;
            stops = value;
            Show();
        }
    }

    /// There is something to send. It can be pressed either way: a question's picked answer needs no words.
    public bool Ready
    {
        get => ready;
        set
        {
            if (ready == value) return;
            ready = value;
            Paint();
        }
    }

    private void Show()
    {
        bool wide = stops && side >= Side;
        Child = stops ? stop : arrow;
        Width = wide ? double.NaN : side;
        Padding = wide ? new Thickness(13, 0, 15, 0) : default;
        Paint();
    }

    private void Paint()
    {
        var p = Theme.P;
        bool over = IsMouseOver && invoke is not null && !p.ContrastTheme;
        if (stops && side >= Side)
        {
            Background = over ? p.BtnHover : p.Btn;
            says.Foreground = square.Background = p.Text;
            return;
        }
        bool main = stops || ready;
        Background = main ? over ? p.MainOver : p.Main : over ? p.BtnHover : p.Tile;
        arrow.Foreground = main ? p.MainInk : p.TextFaint;
        square.Background = p.MainInk;
    }
}
