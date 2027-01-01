using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// The picture of the home as it is now on 설정 › 런처 › 홈 블록, drawn as those of the finished homes are
/// (Launcher.DrawHome), between the other work and only once the home or the look has changed since the last one, which
/// stays in sight meanwhile. It holds nothing once let go of (Drop).
internal sealed class HomeNowPicture
{
    private static readonly Size Card = new(232, 174);

    private HomeState? of;
    private (string Style, bool Dark, bool Acrylic, bool Contrast, Color Accent, Color Card, Color Text, Color Dim, Color Faint, Color OnAccent)? look;
    private HomePictures? drawing;
    private ImageSource? drawn;
    private Image? shown;

    /// A frame with the picture in it, the ground of the launcher round it: a new one for each build of the page.
    public FrameworkElement Frame()
    {
        shown = new Image { Source = drawn, Width = Card.Width, Stretch = Stretch.Uniform, VerticalAlignment = VerticalAlignment.Top };
        var corner = Radii.Raised;
        return new SmoothBorder
        {
            Width = Card.Width,
            Height = Card.Height,
            CornerRadius = corner,
            Background = Theme.P.Solid,
            BorderBrush = Theme.P.Edge,
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Child = new Grid { Margin = new Thickness(-1), Clip = SmoothBorder.Shape(new Rect(Card), corner), Children = { shown } },
        };
    }

    /// Draws the home of now if it is not the one last drawn, or was drawn in another look.
    public void Follow(Launcher launcher)
    {
        var home = HomeState.Now();
        var p = Theme.P;
        // The same liquid style has plates when effects are off. Contrast themes can share an accent but not their ink.
        var now = (UiStyle.Key, p.Dark, Theme.Acrylic, p.ContrastTheme, p.Accent.Color, p.Card.Color,
            p.Text.Color, p.TextDim.Color, p.TextFaint.Color, p.MainInk.Color);
        if (look == now && of?.Same(home) == true) return;
        (of, look) = (home, now);
        drawing?.Rest();
        HomePictures? mine = null;
        mine = drawing = new HomePictures(launcher.Dispatcher, _ => launcher.DrawHome(home, Card, picture =>
        {
            if (drawing != mine) return;
            drawn = picture;
            if (shown is not null) shown.Source = picture;
        }));
        mine.Want([FinishedHome.Now]);
    }

    /// The picture let go of, and one being drawn left.
    public void Drop()
    {
        drawing?.Rest();
        (of, look, drawing, drawn, shown) = (null, null, null, null, null);
    }

    /// QA: the picture is there.
    public bool DoneForQa => drawn is not null;
}
