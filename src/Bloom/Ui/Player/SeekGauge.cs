using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// How far a song is, on a gauge that is its handle too: a press or a drag puts it anywhere (0 … 1), and Chosen comes when
/// the mouse lets go. Not enabled: only shows (JRiver's progress).
internal abstract class SeekGauge : Grid
{
    private const double Faded = 0.55;

    private readonly Gauge gauge;
    private double value;

    /// The place the user chose (mouse released).
    public event Action<double>? Chosen;

    protected SeekGauge(Gauge gauge, CornerRadius ring)
    {
        this.gauge = gauge;
        TutorialParts.TabStop(this, ring);
        Background = Brushes.Transparent; // takes the press beside what is drawn too
        Children.Add(gauge);
        MouseLeftButtonDown += (_, e) =>
        {
            if (!IsEnabled) return;
            Dragging = true;
            CaptureMouse();
            Touched();
            Set(e, null);
            e.Handled = true;
        };
        MouseMove += (_, e) =>
        {
            if (Dragging) Set(e, value);
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!Dragging) return;
            Dragging = false;
            ReleaseMouseCapture();
            Set(e, value);
            Chosen?.Invoke(value);
            e.Handled = true;
        };
        LostMouseCapture += (_, _) =>
        {
            // the window lost the mouse mid-drag (Alt+Tab, the Win key): no release comes, so the drag ends here unchosen
            Dragging = false;
            Paint();
            Touched();
        };
        IsEnabledChanged += (_, _) =>
        {
            Opacity = IsEnabled ? 1 : Faded;
            Cursor = IsEnabled ? Cursors.Hand : null;
            Touched();
        };
        MouseEnter += (_, _) => Touched();
        MouseLeave += (_, _) => Touched();
        IsKeyboardFocusedChanged += (_, _) => Touched();
        Cursor = Cursors.Hand;
    }

    protected bool Dragging { get; private set; }

    /// 0 … 1. A drag in progress is not moved from outside.
    public double Value
    {
        get => value;
        set
        {
            if (Dragging) return;
            this.value = double.IsNaN(value) ? 0 : Math.Clamp(value, 0, 1);
            Paint();
        }
    }

    /// The value in words, where it is shown as something else than a share of 100 (the time played).
    public Func<string>? Says { get; init; }

    /// Which share a point of it stands for; `before`: the one the drag was at, null for the press that begins it.
    protected abstract double At(Point point, double? before);

    private int Share() => (int)Math.Round(value * 100);

    protected override AutomationPeer OnCreateAutomationPeer() =>
        new SliderPeer(this, 0, 100, Share, () => Says?.Invoke() ?? Share().ToString(CultureInfo.InvariantCulture), Choose);

    private void Choose(int percent)
    {
        if (Dragging || percent == Share()) return;
        Value = percent / 100.0;
        Chosen?.Invoke(value);
        SliderPeer.Changed(this);
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Handled || Keyboard.Modifiers != ModifierKeys.None) return;
        int by = e.Key switch { Key.Left or Key.Down => -1, Key.Right or Key.Up => 1, _ => 0 };
        if (by == 0) return;
        e.Handled = true;
        Choose(Math.Clamp(Share() + by, 0, 100));
    }

    private void Set(MouseEventArgs e, double? before)
    {
        value = At(e.GetPosition(this), before);
        Paint();
        SliderPeer.Changed(this);
    }

    /// Draws the value.
    protected virtual void Paint() => gauge.Share = value;

    /// The pointer or the keyboard came or went, or a drag began or ended.
    protected virtual void Touched()
    {
    }
}
