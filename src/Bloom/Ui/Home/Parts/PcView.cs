using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;

namespace Bloom.Ui;

/// One of the PC's parts (App\Pc\PcPart.cs) as a screen shows it, drawn from what is known of the PC (PcState). It follows
/// the PC only while it is on screen: hidden (the launcher hidden, the home drawn anew without it, a search typed) it lets
/// go, and nothing is read or watched for it any more. What is known from before shows at once.
internal abstract class PcView : Panel
{
    private static readonly List<PcView> onScreen = [];

    private IDisposable? hold;

    protected PcView(PcPart part, PcState pc)
    {
        (Part, Pc) = (part, pc);
        Background = Brushes.Transparent; // pressed wherever it is
        IsVisibleChanged += (_, _) => Follow();
    }

    /// Whether one of them is on screen in `window`.
    public static bool AnyIn(Window window) => onScreen.Exists(part => Window.GetWindow(part) == window);

    public PcPart Part { get; }

    protected PcState Pc { get; }

    /// What it shows of the PC.
    protected virtual IEnumerable<PcWant> Wants => Part.Wants;

    /// It shows the PC as it stands now.
    public event Action? Updated;

    /// Draws what is known now. The constructor of each part ends with it.
    protected abstract void Read();

    private void Follow()
    {
        if (IsVisible == hold is not null) return;
        if (hold is { } held)
        {
            Pc.Changed -= Update;
            hold = null;
            held.Dispose();
            onScreen.Remove(this);
            return;
        }
        onScreen.Add(this);
        Pc.Changed += Update;
        hold = Pc.Want(Wants);
        Update(); // what changed while it was hidden
    }

    private void Update()
    {
        Read();
        Updated?.Invoke();
    }

    /// ← → on it while it is chosen: `steps` further up or down; false where it has nothing that moves.
    public virtual bool Step(int steps) => false;

    /// Its height where none is given it.
    protected abstract double Own(double width);

    protected sealed override Size MeasureOverride(Size availableSize)
    {
        double width = double.IsFinite(availableSize.Width) ? availableSize.Width : HomeColumns.ColumnMin;
        var room = new Size(width, double.IsFinite(availableSize.Height) ? availableSize.Height : Own(width));
        Lay(room);
        return room;
    }

    /// Measures its pieces for `room`.
    protected virtual void Lay(Size room)
    {
        foreach (UIElement piece in InternalChildren) piece.Measure(room);
    }

    /// Whether a press anywhere on it is one on the row that holds it.
    protected virtual bool Whole => Part.Shape is PcPartShape.Row or PcPartShape.Key;

    /// A press between what sets something does nothing.
    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!Whole) e.Handled = true;
    }
}
