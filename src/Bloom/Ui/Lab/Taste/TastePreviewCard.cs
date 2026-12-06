using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// 캔버스 미리보기: the canvas as the headless browser drew it, with its file name and 브라우저로 열기 under it. A click on the
/// picture opens the canvas too.
internal static class TastePreviewCard
{
    private const int DecodeWidth = 1600;

    /// `png`: the drawn canvas (null when it could not be drawn); `open` opens index.html in the default browser.
    public static TasteCard Make(string? png, Action open)
    {
        var column = new StackPanel();
        column.Children.Add(Picture(png, open));
        var foot = new Grid { Height = 34, Margin = new Thickness(4, 8, 0, 0) };
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        foot.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var label = Theme.T(Tr("캔버스 미리보기", "Canvas preview"), 12, Theme.P.TextDim, Theme.Regular, false);
        var name = Theme.T(TasteFiles.IndexName, 11, Theme.P.TextFaint, Theme.Regular, false);
        name.FontFamily = Theme.Mono;
        name.Margin = new Thickness(8, 0, 0, 0);
        var button = TasteButton.Small(G.NewWindow, Tr("브라우저로 열기", "Open in browser"), open);
        Grid.SetColumn(name, 1);
        Grid.SetColumn(button, 2);
        foot.Children.Add(label);
        foot.Children.Add(name);
        foot.Children.Add(button);
        column.Children.Add(foot);
        return new TasteCard(column);
    }

    private static FrameworkElement Picture(string? png, Action open)
    {
        if (png is null || !File.Exists(png) || ChatView.TryLoadPicture(png, DecodeWidth) is not { } pic)
        {
            return new SmoothBorder
            {
                Role = () => Radii.Control(8),
                Background = Theme.P.Well,
                Height = 220,
                Child = Theme.T(Tr("미리보기를 그리지 못했습니다. 브라우저로 열어 보세요.", "The preview could not be drawn. Open it in the browser."), 12.5, Theme.P.TextDim, Theme.Regular, false),
            };
        }
        var image = new Image { Source = pic, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly };
        var frame = new SmoothBorder { Role = () => Radii.Row(8), Child = image, Cursor = Cursors.Hand, ToolTip = Tr("브라우저로 열기", "Open in browser") };
        // the picture's square corners are cut to the frame's
        frame.SizeChanged += (_, e) =>
        {
            double r = frame.CornerRadius.TopLeft;
            frame.Clip = new RectangleGeometry(new Rect(0, 0, e.NewSize.Width, e.NewSize.Height), r, r);
        };
        frame.MouseLeftButtonUp += (_, e) =>
        {
            open();
            e.Handled = true;
        };
        return frame;
    }
}
