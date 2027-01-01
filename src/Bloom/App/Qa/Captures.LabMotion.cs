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

/// `--qa-set labmotion`: the lab's running marks frame by frame, in a window off every screen (it must be shown for its
/// animations to tick): a job's steps with 쓰기 running (its ring, its clock, the lines it writes) and the turning ring
/// over a job's picture. `labmotion-NN.png` every FrameMs.
internal static partial class Captures
{
    private const int MotionFrames = 12, FrameMs = 110;
    private const double MotionWidth = 230, MotionPicture = 60;

    private static async Task LabMotionScreens(Host host, Launcher w, string dir)
    {
        Theme.Apply("dark");
        var job = LabStore.New(LabKind.Taste);
        var chat = LabChat.Of(job);
        chat.Begin(TasteStage.Measure.Name()).End(LabStatus.Done);
        var writing = chat.Begin(TasteStage.Write.Name(), job.Ai);
        var steps = new StudioProgress(job) { Margin = new Thickness(0, 18, 0, 0) };
        var mark = new StudioMark();
        mark.Show(running: true, unseen: false);
        var picture = new Grid { Width = MotionPicture, Height = MotionPicture, HorizontalAlignment = HorizontalAlignment.Left };
        picture.Children.Add(new Image { Source = Dashboard(), Stretch = Stretch.UniformToFill });
        picture.Children.Add(mark);
        var page = new StackPanel { Width = MotionWidth, Margin = new Thickness(24) };
        page.Children.Add(picture);
        page.Children.Add(steps);
        var frame = new Border { Background = Theme.P.Solid, Child = page, Height = 340 };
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
        await Task.Delay(400);
        for (int i = 0; i < MotionFrames; i++)
        {
            writing.Text($".piece-{i} {{ border-radius: {i}px; }}\n");
            var shot = new RenderTargetBitmap((int)Math.Ceiling(frame.ActualWidth), (int)Math.Ceiling(frame.ActualHeight), 96, 96, PixelFormats.Pbgra32);
            shot.Render(frame);
            SavePng(shot, Path.Combine(dir, $"labmotion-{i:00}.png"));
            await Task.Delay(FrameMs);
        }
        writing.End(LabStatus.Done);
        steps.Let();
        win.Close();
    }
}
