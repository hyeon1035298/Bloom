using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Media;

namespace Bloom.Ui;

/// A countdown at the weight of the style's figures. Its box is the digits themselves,
/// from their top to the line they stand on, without the room a font keeps over and under its words, so what stands
/// beside or under it lines up with the digits. They stand a little closer than in text, and are drawn smaller where the
/// room is narrower than they are. A new text draws this alone again.
internal sealed class BigDigits : FrameworkElement
{
    /// Of the font's size: how tall its digits are, how much closer they stand, and the room its first digit keeps at its
    /// left, which is left out so the digits start on the line of what is over them.
    private const double DigitHeight = 0.7, Closer = 0.03, Lead = 0.07;

    private readonly double size, digitRoom;
    private readonly Typeface face;
    private Brush ink;
    private string text;
    private FormattedText[] parts;
    private double drawn;

    /// Keep the end time beside the digits readable even when the countdown includes hours.
    public double Beside { get; init; }

    public BigDigits(string text, double size, Brush ink, FontWeight weight)
    {
        this.text = text;
        this.size = drawn = size;
        this.ink = ink;
        face = new Typeface(Theme.Sans, FontStyles.Normal, weight, FontStretches.Normal);
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Bottom;
        digitRoom = Part('0').WidthIncludingTrailingWhitespace;
        parts = Parts();
    }

    public string Text
    {
        get => text;
        set
        {
            if (value == text) return;
            double was = Wide(1);
            text = value;
            parts = Parts();
            if (Math.Abs(Wide(1) - was) > 0.1) InvalidateMeasure();
            InvalidateVisual();
        }
    }

    /// One piece per character: the room between them is set here.
    private FormattedText[] Parts() => [.. text.Select(Part)];

    private FormattedText Part(char c) => new(c.ToString(), CultureInfo.InvariantCulture, FlowDirection.LeftToRight, face, size, ink, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    /// The room of the character at `i`: every digit has as much as a 0, so nothing moves as a time counts down (the font's
    /// thin weights have a narrow 1).
    private double Room(int i) => char.IsAsciiDigit(text[i]) ? digitRoom : parts[i].WidthIncludingTrailingWhitespace;

    /// How wide the digits are, drawn at `scale` of their size.
    private double Wide(double scale) => Math.Max(0, Enumerable.Range(0, parts.Length).Sum(Room) - size * (Closer * Math.Max(0, parts.Length - 1) + Lead)) * scale;

    protected override Size MeasureOverride(Size availableSize)
    {
        double whole = Wide(1), room = Math.Max(availableSize.Width / 2, availableSize.Width - Beside);
        double scale = whole <= 0 || double.IsInfinity(room) || whole <= room ? 1 : room / whole;
        drawn = size * scale;
        return new Size(Wide(scale), drawn * DigitHeight);
    }

    protected override void OnRender(DrawingContext drawingContext)
    {
        double scale = drawn / size;
        if (scale <= 0) return;
        drawingContext.PushTransform(new ScaleTransform(scale, scale));
        double x = -size * Lead, line = size * DigitHeight;
        for (int i = 0; i < parts.Length; i++)
        {
            double room = Room(i);
            drawingContext.DrawText(parts[i], new Point(x + (room - parts[i].WidthIncludingTrailingWhitespace) / 2, line - parts[i].Baseline));
            x += room - size * Closer;
        }
        drawingContext.Pop();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(BigDigits owner) : FrameworkElementAutomationPeer(owner)
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Text;

        protected override string GetClassNameCore() => nameof(BigDigits);

        protected override string GetNameCore() => owner.Text;
    }
}
