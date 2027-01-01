using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Ai;
using Bloom.Search;

namespace Bloom.Ui;

/// What an answer took, on one card over its words (파일 6개 읽음, 명령 2개 실행) with a tick once it is all done: a press
/// unfolds the tools one by one under a line.
internal sealed class WorkFold : Panel
{
    private const double Tall = 44, Words = 13, Icon = 15, Arrow = 10, Side = 14, Gap = 10;
    private const double TickSize = 13, TickMark = 8, LinesAbove = 4, LinesBelow = 12, Line = 1;

    /// How long it takes to unfold, and the most it unfolds by: more is there at once.
    private const double UnfoldMs = 225, Farthest = 320;

    private readonly TextBlock said = Theme.Label("", Words, Theme.P.Text, ellipsis: true, inBorder: true);
    private readonly TextBlock icon = Theme.Glyph(G.Document, Icon, Theme.P.TextDim), chevron = Theme.Glyph(G.Down, Arrow, Theme.P.TextFaint);
    private readonly Grid tick = new() { Width = TickSize, Height = TickSize, Margin = new Thickness(Gap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
    private readonly InvokeBorder key;
    private readonly RotateTransform turn = new();
    private readonly MotionTrack fold = new();
    private readonly StackPanel lines = new() { Visibility = Visibility.Collapsed };
    private readonly RectangleGeometry reveal = new();
    private readonly TranslateTransform shift = new();
    private readonly List<UIElement> below = [];
    private IReadOnlyList<string> done = [];
    private bool open;

    /// The card's ground, drawn through one drawing: a frame of the unfolding changes that alone and lays nothing out.
    private readonly DrawingGroup ground = new();
    private readonly Pen edge = new(Theme.P.CardLine, Line);

    public WorkFold()
    {
        tick.Children.Add(new Ellipse { Fill = Theme.P.Accent });
        tick.Children.Add(Theme.Glyph(G.Check, TickMark, Theme.P.AccentInk));
        // the arrow turns round the middle of its box: its own transform is what centres its ink there
        var arrow = new Border { Width = Arrow, Height = Arrow, Margin = new Thickness(Gap, 0, 0, 0), Child = chevron, RenderTransformOrigin = new Point(0.5, 0.5), RenderTransform = turn };
        icon.Margin = new Thickness(0, 0, Gap, 0);
        var line = new Grid();
        void Put(UIElement part, GridLength width)
        {
            Grid.SetColumn(part, line.ColumnDefinitions.Count);
            line.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            line.Children.Add(part);
        }
        Put(icon, GridLength.Auto);
        Put(said, new GridLength(1, GridUnitType.Star));
        Put(tick, GridLength.Auto);
        Put(arrow, GridLength.Auto);
        key = new InvokeBorder(() => Unfold(!open))
        {
            Child = line,
            Height = Tall,
            Role = () => Radii.Block,
            Padding = new Thickness(Side, 0, Side, 0),
            IsOn = () => open,
        };
        key.TakePointer(plane: true);
        key.TakeKeyboard();
        Children.Add(key);
        Children.Add(lines);
    }

    /// What `work` counts in the line, `each` of its tools under it once unfolded.
    public void Show(AnswerWork work, IReadOnlyList<string> each, bool streaming = false)
    {
        if (said.Text != work.Words)
        {
            said.Text = work.Words;
            AutomationProperties.SetName(key, work.Words);
        }
        icon.Text = GlyphOf(work).ToString();
        tick.Visibility = Done(work, each, streaming) ? Visibility.Visible : Visibility.Collapsed;
        bool folds = each.Count > 0;
        chevron.Visibility = folds ? Visibility.Visible : Visibility.Collapsed;
        key.IsHitTestVisible = key.Focusable = folds;
        if (done.SequenceEqual(each)) return;
        done = each;
        if (open) Fill();
    }

    /// Nothing runs any more, and none of the tools was turned down.
    internal static bool Done(AnswerWork work, IReadOnlyList<string> each, bool streaming = false) =>
        !streaming && work.Running is null && each.All(one => one.StartsWith('✓') || one.StartsWith('ℹ'));

    /// The mark of what it did most.
    internal static char GlyphOf(AnswerWork work) =>
        new (int Count, char Glyph)[] { (work.Read, G.Document), (work.Ran, G.Code), (work.Edits, G.Pen), (work.Others, G.Gears) }.MaxBy(x => x.Count).Glyph;

    /// The lines keep their full size under the clip, even as the last of them close. Only the final layout takes
    /// space in the answer: a frame moves the rows after it, never measures the conversation.
    protected override Size MeasureOverride(Size availableSize)
    {
        key.Measure(new Size(availableSize.Width, Tall));
        lines.Measure(new Size(availableSize.Width, double.PositiveInfinity));
        return new Size(Math.Max(key.DesiredSize.Width, lines.DesiredSize.Width), Tall + Unfolded);
    }

    protected override Size ArrangeOverride(Size finalSize)
    {
        key.Arrange(new Rect(0, 0, finalSize.Width, Tall));
        lines.Arrange(new Rect(0, Tall, finalSize.Width, lines.DesiredSize.Height));
        return finalSize;
    }

    /// The room the lines take now that it is open or not.
    private double Unfolded => open ? lines.DesiredSize.Height : 0;

    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        Paint();
        dc.DrawDrawing(ground);
    }

    /// The card as tall as it is seen now.
    private void Paint()
    {
        using var card = ground.Open();
        var size = new Size(ActualWidth, Math.Max(Tall, Tall + Unfolded + shift.Y));
        if (size.Width <= Line) return;
        card.DrawGeometry(Theme.P.Pane, null, SmoothBorder.Shape(new Rect(size), Radii.Block));
        card.DrawGeometry(null, edge, SmoothBorder.Stroke(size, Radii.Block, Line));
    }

    private void Unfold(bool show)
    {
        if (show == open || show && done.Count == 0) return;
        double seen = Unfolded + shift.Y, angle = turn.Angle;
        open = show;
        InvokeBorder.Toggled(key, open);
        if (open && lines.Visibility != Visibility.Visible)
        {
            Fill();
            lines.Visibility = Visibility.Visible;
            lines.Measure(new Size(ActualWidth, double.PositiveInfinity));
        }
        lines.IsHitTestVisible = open;
        InvalidateMeasure();

        double target = Unfolded, to = open ? 180 : 0;
        if (!Motion.Moves || Math.Abs(seen - target) > Farthest)
        {
            fold.Stop();
            turn.Angle = to;
            Finish();
            return;
        }
        if (!fold.Running) Follow();
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleY * Theme.Scale;
        lines.Clip = reveal;
        // from what is seen: turned back on its way, it goes on from there
        fold.Play(this, UnfoldMs, time =>
        {
            double at = ControlMotion.Ease(time);
            turn.Angle = ControlMotion.Between(angle, to, at);
            shift.Y = Math.Round(ControlMotion.Between(seen - target, 0, at) * pixels) / pixels;
            reveal.Rect = new Rect(0, 0, ActualWidth, Math.Max(0, target + shift.Y - Line));
            Paint();
        }, Finish);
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
        if (!open)
        {
            lines.Visibility = Visibility.Collapsed;
            lines.Children.Clear();
        }
        Paint();
    }

    private void Fill()
    {
        lines.Children.Clear();
        lines.Children.Add(new Border { Height = Line, Background = Theme.P.Rule, Margin = new Thickness(Side, 0, Side, 0) });
        var each = new StackPanel { Margin = new Thickness(Side, LinesAbove, Side, LinesBelow) };
        foreach (string one in done) each.Children.Add(ChatView.DoneLine(one));
        lines.Children.Add(each);
    }
}
