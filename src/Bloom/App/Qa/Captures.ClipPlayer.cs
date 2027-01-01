using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Core;
using Bloom.Music;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// clip-player: the mini player in a window of its own. Its corner is pulled, which gives the song's cover its room, then
    /// the queue and the songs of the other apps are shown.
    private static Task PlayerClip(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "clip-player", async (_, check) =>
    {
        Settings.Current.PlayerMode = PlayerWays.Direct;
        foreach (var (name, artist) in new[]
        {
            (Said("새벽 산책", "Morning Walk"), Said("데모 테이프", "Demo Tape")), ("Paper lanterns", "Studio"), ("First light", "Studio"),
            (Said("늦은 버스", "Late Bus"), Said("데모 테이프", "Demo Tape")), ("Low tide", "Studio"), (Said("창가", "By the Window"), Said("데모 테이프", "Demo Tape")), ("Last stop", "Studio"),
        })
            MusicPlayer.Queue.Add(new Track(Path.Combine(dir, name + ".wav"), name, artist));
        MusicPlayer.Queue.Index = 0;
        Size small = new(420, 180), large = new(340, PlayerPlan.ListHigh + 10);
        using var stage = new ClipStage(720, 640, BackPicture("dark"));
        Theme.Apply("dark");
        var tool = new PlayerTool(static () => { });
        var frame = new SmoothBorder { Child = PlayerSheet(tool, small), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        SheetPaint.Piece(frame, SheetPaint.Alone, Radii.Small);
        var window = new Window { WindowStyle = WindowStyle.None, ShowActivated = false, ShowInTaskbar = false, Left = -32000, Top = -32000, Width = stage.Size.Width, Height = stage.Size.Height, UseLayoutRounding = true, Content = new Grid { Children = { frame } } };
        TextOptions.SetTextFormattingMode(window, TextFormattingMode.Display);
        try
        {
            window.Show();
            await Task.Delay(500);
            var corner = new Point(Math.Round((stage.Size.Width - large.Width) / 2), Math.Round((stage.Size.Height - large.Height) / 2));
            stage.Put(frame, corner, () => Radii.Small);

            using var clip = Film(stage, dir, "player");
            string others = Said("여름 라디오", "Summer Radio");
            ImageSource cover = Cover(0), othersCover = Cover(1);
            clip.Each = () => tool.SongForQa(Seen<TextBlock>(frame).Any(t => t.IsVisible && t.Text == others) ? othersCover : cover, TimeSpan.FromSeconds(74 + clip.Seconds), TimeSpan.FromSeconds(212));
            await clip.Go(new Point(stage.Size.Width * .8, stage.Size.Height * .66), 0.04);
            await clip.Hold(0.7);

            // the window's corner is pulled
            var from = corner + (Vector)small;
            var pulled = corner + (Vector)large;
            await clip.Go(from, 0.5);
            await clip.Grab(() => { });
            await clip.Go(pulled, 1.3, p => (tool.View.Width, tool.View.Height) = (Math.Round(p.X - corner.X), Math.Round(p.Y - corner.Y)));
            await clip.Hold(1.1);

            await Press(Tr("대기열", "Queue"), 0.6);
            await clip.Hold(1.3);
            OtherApps.SetForQa([ClipSong with { Title = others }, ClipSong with { App = "chrome.exe", Title = Said("비 오는 날 재즈", "Rainy Day Jazz"), Artist = "YouTube", Status = MediaStatus.Paused }]);
            await Press(Tr("다른 앱", "Other Apps"), 0.5);
            check("two other apps are shown", OtherApps.Sessions.Count == 2);
            await clip.Hold(1.5);
            await clip.Go(Seen<FrameworkElement>(frame).First(b => b.IsVisible && Equals(b.ToolTip, Tr("뒤로", "Back"))), 0.5);
            await clip.Press();
            await clip.Hold(0.9);
            await Finish(clip, check);

            async Task Press(string name, double seconds)
            {
                await clip.Go(Seen<FrameworkElement>(frame).First(b => b.IsVisible && (Equals(b.ToolTip, name) || b is InvokeBorder && System.Windows.Automation.AutomationProperties.GetName(b) == name)), seconds);
                await clip.Press();
            }
        }
        finally
        {
            tool.Closed();
            window.Close();
            MusicPlayer.Queue.Clear();
            OtherApps.Forget();
        }
    });
}
