using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Decode only a visible plate, once. The saved aspect ratio is enough to lay out the home before the file is opened.
internal sealed class PicturePlate : InvokeBorder
{
    private const double Fallback = 16.0 / 9, Icon = 20, Letter = 14, Gap = 8;
    private bool started;

    public static HomeSpec Sizes(double wide, double? aspect)
    {
        double ratio = aspect is > 0 and < double.PositiveInfinity ? aspect.Value : Fallback;
        double rows = ((wide + 2 * HomeSpot.Side) / ratio + HomeGrid.Gap) / HomeGrid.Module - 1;
        return HomeSpec.Between(2, 30, (int)Math.Round(Math.Clamp(rows, 2, 30)), 90);
    }

    public static PicturePlate Of(HomeSpot at, string? path, Action choose)
    {
        PicturePlate? hit = null;
        void Open()
        {
            if (hit?.Background is ImageBrush && path is not null && File.Exists(path)) Launch.Open(path);
            else choose();
        }
        return hit = new PicturePlate(at, path, Open, choose);
    }

    private PicturePlate(HomeSpot at, string? path, Action open, Action choose) : base(open)
    {
        CornerRadius = Radii.Card;
        Margin = new Thickness(0, (int)at.Head * HomeGrid.Module, 0, 0);
        Background = Brushes.Transparent;
        TakePointer();
        MouseRightButtonUp += (_, e) =>
        {
            e.Handled = true;
            choose();
        };
        if (path is null)
        {
            Prompt(Tr("그림 고르기", "Choose a picture"));
            return;
        }
        IsVisibleChanged += async (_, _) =>
        {
            if (!IsVisible || started) return;
            started = true;
            var dpi = VisualTreeHelper.GetDpi(this);
            double scale = dpi.PixelsPerDip * Theme.Scale;
            var picture = await Task.Run(() => Load(path, at.Wide * scale, HomeGrid.High(at.Rows + 1) * scale));
            if (picture is null) Prompt(Tr("그림을 찾을 수 없습니다", "The picture cannot be found"));
            else Show(picture, path);
        };
    }

    private void Prompt(string words)
    {
        ToolTip = words;
        var prompt = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 6, 0) };
        prompt.Children.Add(Theme.Glyph('\uEB9F', Icon, Theme.P.TextDim));
        var label = Theme.T(words, Letter, Theme.P.TextDim);
        label.TextAlignment = TextAlignment.Center;
        label.TextWrapping = TextWrapping.Wrap;
        label.MaxHeight = 42;
        label.Margin = new Thickness(0, Gap, 0, 0);
        prompt.Children.Add(label);
        Child = prompt;
    }

    internal void Show(BitmapSource picture, string path)
    {
        Child = null;
        ToolTip = Path.GetFileName(path);
        Background = new ImageBrush(picture) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Center, AlignmentY = AlignmentY.Center };
    }

    internal static bool Accepts(string path) => Path.IsPathFullyQualified(path) && !DocLink.IsNetwork(path) && PictureFiles.IsPictureName(path);

    private static BitmapSource? Load(string path, double wide, double high)
    {
        if (!Accepts(path)) return null;
        var (w, h) = PictureFiles.Size(path);
        if (w <= 0 || h <= 0) return null;
        // Bound the decoded area even for a very long panorama cropped into a tall plate.
        const double maxPixels = 12_000_000;
        double fit = Math.Min(1, Math.Max(wide / w, high / h));
        double scale = Math.Min(fit, Math.Sqrt(maxPixels / w / h));
        return PictureFiles.Load(path, Math.Max(1, (int)Math.Ceiling(w * scale)));
    }
}
