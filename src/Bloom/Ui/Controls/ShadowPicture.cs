using System;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Bloom.Ui;

/// 이슬's long soft shadows under a floating card (a menu, the 더보기 panel) as one picture, the way the approved frame
/// draws them (CSS box-shadow: the card's shape moved down and blurred, each layer at its own opacity, the layers laid
/// over one another). Each pixel's darkness comes from its distance to the card's rounded outline through a Gaussian
/// step, which a straight edge's blur is exactly and a corner's nearly, so it falls off smoothly in 1 px steps instead
/// of the rings' bands. Worked out once per card size; the card draws it under itself.
internal static class ShadowPicture
{
    /// The picture for a card `size` (dip) with corner `radius` and the layers `shadows` (one colour: the first's), and
    /// how far it reaches past the card on every side (its top-left corner is at -reach, -reach).
    public static (BitmapSource Picture, double Reach) Make(Size size, double radius, DewShadow[] shadows)
    {
        double reach = 0;
        foreach (var s in shadows) reach = Math.Max(reach, Reach(s));
        int w = (int)Math.Ceiling(size.Width + 2 * reach), h = (int)Math.Ceiling(size.Height + 2 * reach);
        var px = new byte[w * h * 4];
        var colour = shadows.Length > 0 ? shadows[0].Color : Colors.Black;
        double hw = size.Width / 2, hh = size.Height / 2, r = Math.Min(radius, Math.Min(hw, hh));
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                double clear = 1; // how much of what is behind still shows through every layer
                foreach (var s in shadows)
                {
                    if (s.Opacity <= 0) continue;
                    // the pixel's centre against the card moved down by the layer's offset
                    double dx = x + 0.5 - reach - hw, dy = y + 0.5 - reach - s.OffsetY - hh;
                    double d = Outside(dx, dy, hw, hh, r);
                    double sigma = Math.Max(0.5, s.Blur / 2); // CSS: the blur radius is twice the deviation
                    clear *= 1 - s.Opacity * Below(d / sigma);
                }
                double a = 1 - clear;
                int i = (y * w + x) * 4;
                px[i] = (byte)Math.Round(colour.B * a);
                px[i + 1] = (byte)Math.Round(colour.G * a);
                px[i + 2] = (byte)Math.Round(colour.R * a);
                px[i + 3] = (byte)Math.Round(255 * a);
            }
        var picture = BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, px, w * 4);
        picture.Freeze();
        return (picture, reach);
    }

    /// How far one layer shows past the card: its blur's two and a half deviations past its offset.
    public static double Reach(DewShadow s) => s.Opacity <= 0 ? 0 : 1.25 * s.Blur + Math.Abs(s.OffsetY);

    /// The signed distance from a point (relative to the card's centre) to the rounded outline: below 0 inside.
    private static double Outside(double x, double y, double hw, double hh, double r)
    {
        double qx = Math.Abs(x) - (hw - r), qy = Math.Abs(y) - (hh - r);
        double ox = Math.Max(qx, 0), oy = Math.Max(qy, 0);
        return Math.Sqrt(ox * ox + oy * oy) + Math.Min(Math.Max(qx, qy), 0) - r;
    }

    /// The share of a Gaussian (deviation 1) beyond `t`: 1 deep inside, ½ on the outline, 0 far outside.
    private static double Below(double t) => 0.5 * Erfc(t / Math.Sqrt(2));

    /// The complementary error function (Numerical Recipes' erfcc, relative error under 1.2e-7).
    private static double Erfc(double x)
    {
        double z = Math.Abs(x), t = 1 / (1 + 0.5 * z);
        double r = t * Math.Exp(-z * z - 1.26551223 + t * (1.00002368 + t * (0.37409196 + t * (0.09678418 + t * (-0.18628806 + t * (0.27886807 + t * (-1.13520398 + t * (1.48851587 + t * (-0.82215223 + t * 0.17087277)))))))));
        return x >= 0 ? r : 2 - r;
    }
}
