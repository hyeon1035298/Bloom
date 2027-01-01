using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// The middle of the lab: the canvas between its rulers, and over it what stands still while the canvas moves (a new
/// job's drop place, a notice).
internal sealed class StudioStage : Grid, IStyled
{
    private readonly StudioRuler across, down;
    private readonly Border corner;

    public StudioStage(bool percent = false, bool sheet = false)
    {
        Canvas = new StudioCanvas { Sheet = sheet };
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(StudioRuler.Thick) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(StudioRuler.Thick) });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        across = new StudioRuler(Canvas, false) { Percent = percent };
        down = new StudioRuler(Canvas, true) { Percent = percent };
        SetColumn(across, 1);
        SetRow(down, 1);
        SetColumn(Canvas, 1);
        SetRow(Canvas, 1);
        corner = new Border { BorderBrush = StudioRule.Ink };
        PaintCorner();
        Children.Add(corner);
        Children.Add(across);
        Children.Add(down);
        Children.Add(Canvas);
        SetColumn(Over, 1);
        SetRow(Over, 1);
        Children.Add(Over);
    }

    public StudioCanvas Canvas { get; }

    /// Laid over the canvas, standing still.
    public Grid Over { get; } = new() { Background = null };

    /// `what` alone over the canvas (null: nothing).
    public void Cover(FrameworkElement? what)
    {
        Over.Children.Clear();
        if (what is not null) Over.Children.Add(what);
    }

    public void Restyle()
    {
        PaintCorner();
        across.InvalidateVisual();
        down.InvalidateVisual();
        Canvas.Redraw();
    }

    private void PaintCorner()
    {
        corner.Background = RulerGround;
        corner.BorderThickness = StyleForm.Now.Bands.Lines ? new Thickness(0, 0, 1, 1) : default;
    }

    /// The canvas's ground, opaque in every style: a wallpaper showing through would tint the work.
    public static SolidColorBrush Ground => Theme.P.CodeWell;

    /// The rulers' ground.
    public static SolidColorBrush RulerGround => Theme.P.Solid;
}
