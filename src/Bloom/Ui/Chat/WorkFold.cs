using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// What an answer took, in one line over its words (파일 6개 읽음, 명령 2개 실행): a press unfolds the tools one by one.
internal sealed class WorkFold : Panel
{
    private const double Tall = 30, Words = 13, Arrow = 10, ArrowBox = 12, Gap = 8;
    private const double Farthest = 7 * Tall;

    private readonly TextBlock said = Theme.Label("", Words, Theme.P.TextDim, inBorder: true);
    private readonly InvokeBorder key;
    private readonly RotateTransform turn = new();
    private readonly MotionTrack arrow = new(), fold = new();
    private readonly StackPanel lines = new() { Margin = new Thickness(2, 2, 0, 4), Visibility = Visibility.Collapsed };
    private readonly RectangleGeometry reveal = new();
    private readonly TranslateTransform shift = new();
    private readonly List<UIElement> below = [];
    private IReadOnlyList<string> done = [];
    private bool open;

    public WorkFold()
    {
        var icon = Theme.Glyph(G.Right, Arrow, Theme.P.TextDim);
        icon.RenderTransformOrigin = new Point(0.5, 0.5);
        icon.RenderTransform = turn;
        var line = new StackPanel { Orientation = Orientation.Horizontal };
        line.Children.Add(new Border { Width = ArrowBox, Margin = new Thickness(0, 0, Gap, 0), Child = icon });
        line.Children.Add(said);
        key = ButtonLook.Quiet(new InvokeBorder(() => Unfold(!open))
        {
            Child = line,
            Height = Tall,
            Role = () => Radii.Control(Tall),
            Padding = new Thickness(10, 0, 14, 0),
            HorizontalAlignment = HorizontalAlignment.Left,
            IsOn = () => open,
        });
        key.TakePointer();
        key.TakeKeyboard();
        Children.Add(key);
        Children.Add(lines);
    }

    /// `words` in the line, `each` under it once unfolded.
    public void Show(string words, IReadOnlyList<string> each)
    {
        if (said.Text != words)
        {
            said.Text = words;
            AutomationProperties.SetName(key, words);
        }
        if (done.SequenceEqual(each)) return;
        done = each;
        if (open) Fill();
    }

    /// The lines keep their full size under the clip, even as the last of them close. Only the final layout takes
    /// space in the answer: a frame moves the rows after it, never measures the conversation.
    protected override Size MeasureOverride(Size availableSize)
    {
        key.Measure(availableSize);
        lines.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        return new Size(Math.Max(key.DesiredSize.Width, lines.DesiredSize.Width), Tall + (open ? lines.DesiredSize.Height : 0));
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        key.Arrange(new Rect(0, 0, finalSize.Width, Tall));
        lines.Arrange(new Rect(0, Tall, finalSize.Width, lines.DesiredSize.Height));
        return finalSize;
    }

    private void Unfold(bool show)
    {
        if (show == open) return;
        double seen = (open ? lines.DesiredSize.Height : 0) + shift.Y;
        open = show;
        InvokeBorder.Toggled(key, open);
        double angle = open ? 90 : 0;
        arrow.Settle(this, turn.Angle - angle, d => turn.Angle = angle + d, Motion.Quick);
        if (open && lines.Visibility != Visibility.Visible)
        {
            Fill();
            lines.Visibility = Visibility.Visible;
            lines.Measure(new Size(ActualWidth, double.PositiveInfinity));
        }
        lines.IsHitTestVisible = open;
        InvalidateMeasure();

        double target = open ? lines.DesiredSize.Height : 0;
        if (!Motion.Moves || Math.Abs(seen - target) > Farthest)
        {
            fold.Stop();
            Finish();
            return;
        }
        if (!fold.Running) Follow();
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleY * Theme.Scale;
        lines.Clip = reveal;
        fold.Settle(this, seen - target, d =>
        {
            if (!fold.Running)
            {
                Finish();
                return;
            }
            shift.Y = Math.Round(d * pixels) / pixels;
            reveal.Rect = new Rect(0, 0, ActualWidth, Math.Max(0, target + shift.Y - lines.Margin.Top));
        });
    }

    /// The rest of this answer, then the later messages. Leave the conversation's own wheel transform alone.
    private void Follow()
    {
        FrameworkElement row = this;
        while (row.Parent is StackPanel stack)
        {
            for (int i = stack.Children.IndexOf(row) + 1; i < stack.Children.Count; i++)
            {
                var next = stack.Children[i];
                if (next.ReadLocalValue(RenderTransformProperty) != DependencyProperty.UnsetValue) continue;
                next.RenderTransform = shift;
                below.Add(next);
            }
            row = stack;
        }
    }

    private void Finish()
    {
        foreach (var row in below)
            if (row.RenderTransform == shift) row.ClearValue(RenderTransformProperty);
        below.Clear();
        shift.Y = 0;
        lines.Clip = null;
        if (open) return;
        lines.Visibility = Visibility.Collapsed;
        lines.Children.Clear();
    }

    private void Fill()
    {
        lines.Children.Clear();
        foreach (string one in done) lines.Children.Add(ChatView.DoneLine(one));
    }
}
