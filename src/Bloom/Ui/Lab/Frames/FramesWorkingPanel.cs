using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Bloom.Ui;

/// While the AI looks at the picture: the picture itself, a line saying what is going on and the sweeping work line.
internal sealed class FramesWorkingPanel : StackPanel
{
    private const double ThumbMax = 360, LineWidth = 220;

    private readonly Image thumb = new() { Stretch = Stretch.Uniform, MaxHeight = ThumbMax, MaxWidth = ThumbMax, HorizontalAlignment = HorizontalAlignment.Center };
    private readonly WorkLine work = new() { Width = LineWidth, Margin = new Thickness(0, 14, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };

    public FramesWorkingPanel()
    {
        HorizontalAlignment = HorizontalAlignment.Center;
        VerticalAlignment = VerticalAlignment.Center;
        Children.Add(thumb);
        var text = Theme.T(Tr("AI가 기기와 배경을 고르고 있습니다", "The AI is choosing the device and background"), 13, Theme.P.TextDim, Theme.Regular, false);
        text.Margin = new Thickness(0, 16, 0, 0);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        Children.Add(text);
        Children.Add(work);
    }

    /// Shows the picture asked about; the work line sweeps while the panel is on screen.
    public void Show(ImageSource? picture)
    {
        thumb.Source = picture;
        work.Working = true;
    }

    public void Rest() => work.Working = false;
}
