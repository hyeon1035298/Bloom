using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Lab;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set labmotion`: the 디자인 실험실's running marks frame by frame, in a window off every screen (it must be shown
/// for its animations to tick): Extract Taste's stage line with 쓰기 running, a list row's turning ring and the working
/// panel (a made-up picture, the sweeping line, the time). `labmotion-NN.png` every FrameMs.
internal static partial class Captures
{
    private const int MotionFrames = 12, FrameMs = 110;
    private const double MotionWidth = 760;

    private static async Task LabMotionScreens(Host host, Launcher w, string dir)
    {
        Theme.Apply("dark");
        var stages = new TasteStageLine();
        stages.Show(TasteProgress.Start.Begin(TasteStage.Measure).Finish().Begin(TasteStage.Write), false);
        var row = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(4, 18, 0, 0) };
        row.Children.Add(new WorkRing(10, 1.6, Theme.P.Accent) { VerticalAlignment = VerticalAlignment.Center });
        var name = Theme.T("1_Thumbnail", 13, Theme.P.Text, Theme.Semi);
        name.Margin = new Thickness(9, 0, 0, 0);
        row.Children.Add(name);
        var working = new LabWorkingPanel { Margin = new Thickness(0, 30, 0, 0) };
        var page = new StackPanel { Width = MotionWidth, Margin = new Thickness(24) };
        page.Children.Add(stages);
        page.Children.Add(row);
        page.Children.Add(working);
        var frame = new Border { Background = Theme.P.Solid, Child = page };
        var win = new Window
        {
            Content = frame,
            SizeToContent = SizeToContent.WidthAndHeight,
            WindowStyle = WindowStyle.None,
            ResizeMode = ResizeMode.NoResize,
            ShowInTaskbar = false,
            ShowActivated = false,
            Left = -20000,
            Top = -20000,
        };
        win.Show();
        working.Show(Dashboard(), DateTime.Now.AddSeconds(-42));
        await Task.Delay(400);
        for (int i = 0; i < MotionFrames; i++)
        {
            var shot = new RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth), (int)Math.Ceiling(frame.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            shot.Render(frame);
            SavePng(shot, Path.Combine(dir, $"labmotion-{i:00}.png"));
            await Task.Delay(FrameMs);
        }
        working.Rest();
        win.Close();
    }
}
