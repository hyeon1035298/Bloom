using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A span on a line of settings (a monitor's brightness range): LevelSlider's line with two handles, filled between them,
/// the span written before it. A press moves the nearer handle there and dragging moves it, never past the other (`gap`
/// apart at least); letting go keeps it (Picked).
internal sealed class RangeSlider : StackPanel, IStyled
{
    private readonly int min, max, gap;
    private readonly Func<int, int, string> label;
    private readonly TextBlock text;
    private readonly Line line;
    private bool dragging, movingHigh;
    public int Low { get; private set; }
    public int High { get; private set; }
    public event Action<int, int>? Picked;

    public RangeSlider(int low, int high, int min, int max, int gap, Func<int, int, string> label)
    {
        this.min = min;
        this.max = max;
        this.gap = gap;
        this.label = label;
        Orientation = Orientation.Horizontal;
        VerticalAlignment = VerticalAlignment.Center;
        text = LevelSlider.Words(TextAlignment.Right);
        text.MinWidth = LevelSlider.WordsWide;
        Children.Add(text);
        line = new Line(this);
        Children.Add(line);
        line.MouseLeftButtonDown += (_, e) =>
        {
            double x = e.GetPosition(line).X;
            movingHigh = Math.Abs(x - At(High)) < Math.Abs(x - At(Low)) || (Low == High && x > At(High));
            dragging = line.CaptureMouse();
            Follow(e);
            if (!dragging) Picked?.Invoke(Low, High);
            e.Handled = true;
        };
        line.MouseMove += (_, e) =>
        {
            if (dragging && e.LeftButton == MouseButtonState.Pressed) Follow(e);
        };
        line.MouseLeftButtonUp += (_, e) =>
        {
            line.ReleaseMouseCapture();
            e.Handled = true;
        };
        line.LostMouseCapture += (_, _) =>
        {
            if (!dragging) return;
            dragging = false;
            Picked?.Invoke(Low, High);
        };
        int lo = Math.Clamp(low, min, max - gap); // the high handle is kept gap above the low one as placed, not as given (a low saved at max)
        Show(lo, Math.Clamp(high, lo + gap, max));
    }

    private static SliderSize Form => StyleForm.Now.Slider;

    public void Restyle() => line.Place();

    /// What each handle sets, for a screen reader.
    public void Call(string lowest, string highest)
    {
        AutomationProperties.SetName(line.Low, lowest);
        AutomationProperties.SetName(line.High, highest);
    }

    /// One of the two handles where the line draws it: a slider of its own to screen readers.
    private sealed class Handle : FrameworkElement
    {
        private readonly RangeSlider range;
        private readonly bool highOne;

        public Handle(RangeSlider range, bool highOne)
        {
            this.range = range;
            this.highOne = highOne;
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Center;
            TutorialParts.TabStop(this, Radii.Control(Form.Across));
            Tag = (Func<Key, bool>)Step;
        }

        private int Value => highOne ? range.High : range.Low;

        /// Its middle at `at` on the line.
        public void Stand(double at)
        {
            (Width, Height) = (Form.Along, Form.Across);
            Margin = new Thickness(at - Form.Along / 2, 0, 0, 0);
        }

        private (int low, int high) Limits() => highOne ? (range.Low + range.gap, range.max) : (range.min, range.High - range.gap);

        private bool Step(Key key)
        {
            if (Keyboard.Modifiers != ModifierKeys.None) return false;
            var (low, high) = Limits();
            int? next = key switch
            {
                Key.Left or Key.Down => Value - 1,
                Key.Right or Key.Up => Value + 1,
                Key.Home => low,
                Key.End => high,
                _ => null,
            };
            if (next is null) return false;
            Pick(Math.Clamp(next.Value, low, high));
            return true;
        }

        private void Pick(int to)
        {
            if (to == Value) return;
            range.Put(to, highOne);
            range.Picked?.Invoke(range.Low, range.High);
        }

        protected override AutomationPeer OnCreateAutomationPeer() =>
            new SliderPeer(this, range.min, range.max, () => Value, () => Value.ToString(CultureInfo.InvariantCulture), Pick, Limits);
    }

    /// The line and its handles, drawn as one (SliderLine).
    private sealed class Line : Grid
    {
        private readonly RangeSlider range;

        public readonly Handle Low, High;

        public Line(RangeSlider range)
        {
            this.range = range;
            Width = LevelSlider.LineWide;
            Height = LevelSlider.LineTall;
            Background = Brushes.Transparent;
            Cursor = Cursors.Hand;
            Low = new Handle(range, false);
            High = new Handle(range, true);
            Children.Add(Low);
            Children.Add(High);
        }

        public void Place()
        {
            Low.Stand(range.At(range.Low));
            High.Stand(range.At(range.High));
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            base.OnRender(dc);
            var p = Theme.P;
            SliderLine.Between(dc, new Rect(RenderSize), range.ShareOf(range.Low), range.ShareOf(range.High), Form, p.Mark, p.Track, p.Text);
        }
    }

    private double ShareOf(int v) => (v - min) / (double)Math.Max(1, max - min);

    private double At(int v) => SliderLine.At(ShareOf(v), LevelSlider.LineWide, Form);

    private void Follow(MouseEventArgs e)
    {
        if (PresentationSource.FromVisual(line) is null) return;
        Put(min + (int)Math.Round(SliderLine.Share(e.GetPosition(line).X, LevelSlider.LineWide, Form) * (max - min)), movingHigh);
    }

    private void Put(int v, bool highOne)
    {
        if (highOne) Show(Low, Math.Clamp(v, Low + gap, max));
        else Show(Math.Clamp(v, min, High - gap), High);
    }

    private void Show(int lo, int hi)
    {
        Low = lo;
        High = hi;
        line.Place();
        text.Text = label(lo, hi);
        SliderPeer.Changed(line.Low);
        SliderPeer.Changed(line.High);
    }
}
