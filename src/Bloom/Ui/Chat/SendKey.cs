using System;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// The composer's send key: a key with an arrow, which grows into a button that says 정지 while an answer is being
/// made that a press would stop.
internal sealed class SendKey : SmoothBorder
{
    public const double Side = 36;
    private const double Arrow = 16, Square = 11, SquareCorner = 2.5, Words = 14, Gap = 9;

    /// Segoe Fluent's "Up" arrow.
    private const char SendArrow = '\uE74A';

    private readonly TextBlock arrow = Theme.Glyph(SendArrow, Arrow, Theme.P.MainInk);
    private readonly TextBlock says = Theme.Label(Tr("정지", "Stop"), Words, Theme.P.Text, Theme.Regular, inBorder: true);
    private readonly SmoothBorder square = new() { Width = Square, Height = Square, CornerRadius = new CornerRadius(SquareCorner), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, Gap, 0) };
    private readonly StackPanel stop = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private bool stops;

    private readonly Action? invoke;

    /// With no action this is only the face inside another button, not a second keyboard or reader target.
    public SendKey(Action? press = null)
    {
        Height = Side;
        Role = () => Radii.Control(Side);
        Cursor = Cursors.Hand;
        stop.Children.Add(square);
        stop.Children.Add(says);
        Look = _ => Show(stops);
        if (press is null)
        {
            IsHitTestVisible = false;
            return;
        }
        invoke = press;
        TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2));
        TutorialParts.Keys(this, press, enter: true);
        MouseLeftButtonUp += (_, e) =>
        {
            press();
            e.Handled = true;
        };
    }

    protected override AutomationPeer? OnCreateAutomationPeer() => invoke is null ? null : new InvokeBorder.Peer(this, invoke);

    /// A press stops the answer rather than sending what is typed.
    public bool Stops
    {
        get => stops;
        set
        {
            if (stops != value) Show(value);
        }
    }

    private void Show(bool stopping)
    {
        stops = stopping;
        Background = stopping ? Theme.P.Btn : Theme.P.Main;
        arrow.Foreground = Theme.P.MainInk;
        says.Foreground = square.Background = Theme.P.Text;
        Child = stopping ? stop : arrow;
        Width = stopping ? double.NaN : Side;
        Padding = !stopping ? new Thickness() : new(13, 0, 15, 0);
    }
}
