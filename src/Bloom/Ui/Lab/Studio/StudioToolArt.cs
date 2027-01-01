using System;
using System.Windows;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// What a tool does as a small drawing for its card on 모두 보기, in the accent presets' colours: a poster taken apart
/// into layers, letters with the room between them measured, colours and type taken out, a capture in a phone.
internal sealed class StudioToolArt(LabKind kind) : FrameworkElement, IStyled
{
    /// The drawing's own size; it is scaled to cover its place.
    private const double W = 220, H = 116;

    private static Brush Tone(string preset, bool dark) => new SolidColorBrush(Accents.Swatch(Accents.Find(preset) ?? Accents.All[0], dark));

    private static readonly Brush Paper = Tone("gray", true), Ink = Tone("gray", false);

    public void Restyle() => InvalidateVisual();

    protected override void OnRender(DrawingContext dc)
    {
        double k = Math.Max(ActualWidth / W, ActualHeight / H);
        dc.PushClip(SmoothBorder.Shape(new Rect(RenderSize), Radii.Raised, 0));
        if (kind != LabKind.ImagePrompt) dc.PushTransform(new MatrixTransform(k, 0, 0, k, (ActualWidth - W * k) / 2, (ActualHeight - H * k) / 2));
        else dc.PushTransform(new ScaleTransform(k, k)); // its layers' names keep to the poster's side
        switch (kind)
        {
            case LabKind.ImagePrompt:
                Poster(dc);
                break;
            case LabKind.TypeQa:
                Letters(dc);
                break;
            case LabKind.Taste:
                Taken(dc);
                break;
            default:
                Phone(dc);
                break;
        }
        dc.Pop();
        dc.Pop();
    }

    private static void Poster(DrawingContext dc)
    {
        const double Page = 98;
        dc.PushClip(new RectangleGeometry(new Rect(0, 0, Page, H)));
        dc.DrawRectangle(Paper, null, new Rect(0, 0, Page, H));
        dc.DrawEllipse(Tone("tangerine", false), null, new Point(68, 30), 31, 31);
        Brush blue = Tone("sky", false);
        for (int i = 0; i < 5; i++)
        {
            double r = 26 - i * 5.5;
            var arch = new StreamGeometry();
            using (var g = arch.Open())
            {
                g.BeginFigure(new Point(34 - r, H), false, false);
                g.LineTo(new Point(34 - r, 74), true, false);
                g.ArcTo(new Point(34 + r, 74), new Size(r, r), 0, false, SweepDirection.Clockwise, true, false);
                g.LineTo(new Point(34 + r, H), true, false);
            }
            dc.DrawGeometry(null, new Pen(blue, 3.4), arch);
        }
        dc.DrawEllipse(Tone("lemon", true), null, new Point(80, 88), 17, 17);
        dc.Pop();
        Brush[] tones = [Paper, Tone("tangerine", false), blue, Tone("lemon", true)];
        double[] lengths = [62, 44, 56, 34];
        for (int i = 0; i < tones.Length; i++)
        {
            double y = 22 + i * 24;
            dc.DrawRoundedRectangle(tones[i], null, new Rect(Page + 14, y - 5, 10, 10), 3, 3);
            dc.DrawRoundedRectangle(Theme.P.TextFaint, null, new Rect(Page + 32, y - 2, lengths[i], 4), 2, 2);
        }
    }

    private static void Letters(DrawingContext dc)
    {
        const double Size = 92, Gap = 30;
        dc.DrawRectangle(Tone("rose", true), null, new Rect(0, 0, W, H));
        Brush ink = Tone("mint", false);
        var one = StudioPen.Words("H", Size, ink, FontWeights.Black, 1);
        var two = StudioPen.Words("O", Size, ink, FontWeights.Black, 1);
        double left = (W - one.Width - Gap - two.Width) / 2, top = (H - one.Height) / 2;
        dc.DrawText(one, new Point(left, top));
        dc.DrawText(two, new Point(left + one.Width + Gap, top));
        var room = new Rect(left + one.Width, 0, Gap, H);
        dc.DrawRectangle(Tone("lemon", true), null, room);
        var edge = new Pen(Ink, 1);
        dc.DrawLine(edge, room.TopLeft, room.BottomLeft);
        dc.DrawLine(edge, room.TopRight, room.BottomRight);
        double mid = room.X + room.Width / 2, y = H - 20;
        dc.DrawRoundedRectangle(Ink, null, new Rect(mid - 25, y - 10, 50, 20), 6, 6);
        dc.DrawLine(new Pen(Paper, 2), new Point(mid - 14, y), new Point(mid + 14, y));
        dc.DrawLine(new Pen(Paper, 2), new Point(mid - 14, y - 4), new Point(mid - 14, y + 4));
        dc.DrawLine(new Pen(Paper, 2), new Point(mid + 14, y - 4), new Point(mid + 14, y + 4));
    }

    private static void Taken(DrawingContext dc)
    {
        dc.DrawRectangle(Paper, null, new Rect(0, 0, W, H));
        dc.DrawRoundedRectangle(Tone("lemon", true), null, new Rect(9, 9, 92, 98), 5, 5);
        var ag = StudioPen.Words("Ag", 54, Ink, FontWeights.Black, 1);
        dc.DrawText(ag, new Point(9 + (92 - ag.Width) / 2, 9 + (98 - ag.Height) / 2));
        Brush[] tones = [Ink, Tone("mint", false), Tone("tangerine", true)];
        for (int i = 0; i < tones.Length; i++) dc.DrawRoundedRectangle(tones[i], null, new Rect(109 + i * 35, 9, 31, 66), 5, 5);
        dc.DrawRoundedRectangle(Ink, null, new Rect(109, 84, 78, 5), 2.5, 2.5);
        dc.DrawRoundedRectangle(Tone("gray", false), null, new Rect(109, 95, 54, 4), 2, 2);
    }

    private static void Phone(DrawingContext dc)
    {
        dc.DrawRectangle(Tone("sky", true), null, new Rect(0, 0, W, H));
        dc.DrawRoundedRectangle(Ink, null, new Rect(62, 12, 96, 190), 17, 17);
        dc.DrawRoundedRectangle(Paper, null, new Rect(66, 16, 88, 182), 13, 13);
        dc.DrawRoundedRectangle(Ink, null, new Rect(95, 21, 30, 8), 4, 4);
        dc.DrawRoundedRectangle(Ink, null, new Rect(74, 39, 34, 7), 3, 3);
        Brush line = Tone("lavender", true), mark = Tone("rose", false);
        for (int i = 0; i < 3; i++)
        {
            double y = 56 + i * 20;
            dc.DrawRoundedRectangle(Palette.OffWhiteBrush, null, new Rect(72, y, 76, 16), 5, 5);
            dc.DrawEllipse(mark, null, new Point(81, y + 8), 3.5, 3.5);
            dc.DrawRoundedRectangle(line, null, new Rect(90, y + 6, 46 - i * 9, 4), 2, 2);
        }
    }
}
