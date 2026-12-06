using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// A picture drawn from the prompts: the picture, "r01, ChatGPT" and how long ago, and under them 복사 and PNG 저장. A
/// click on the picture opens it.
internal sealed class DrawnPictureCard : StackPanel
{
    private const double PictureHeight = 280, PictureWidthMax = 240;

    private readonly string file;
    private readonly ILabHost host;

    public DrawnPictureCard(LabSession session, LabResult result, ILabHost host)
    {
        this.host = host;
        file = Path.Combine(session.Folder, result.Path);
        var picture = new ReferencePicture(file) { Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, MaxHeight = PictureHeight, MaxWidth = PictureWidthMax };
        picture.MouseLeftButtonUp += (_, e) =>
        {
            host.Open(file);
            e.Handled = true;
        };
        Children.Add(picture);
        var caption = new Grid { Margin = new Thickness(0, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        picture.SizeChanged += (_, _) => caption.Width = picture.ActualWidth; // the line is as wide as the picture
        caption.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        caption.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        caption.Children.Add(Theme.T(result.Note is { Length: > 0 } ? $"{result.Name}, {result.Note}" : result.Name, 11.5, Theme.P.TextDim, Theme.Regular));
        var ago = Theme.T(Ago(File.Exists(file) ? File.GetLastWriteTime(file) : DateTime.Now), 11.5, Theme.P.TextFaint, Theme.Regular, false);
        Grid.SetColumn(ago, 1);
        caption.Children.Add(ago);
        Children.Add(caption);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-10, 4, 0, 0) };
        PromptGhostButton? copy = null;
        copy = new PromptGhostButton(G.Copy, Tr("복사", "Copy"), () =>
        {
            if (Copy()) copy!.Flash(Tr("복사됨", "Copied"));
        });
        tools.Children.Add(copy);
        tools.Children.Add(new PromptGhostButton(G.Save, Tr("PNG 저장", "Save PNG"), Save));
        Children.Add(tools);
    }

    /// The picture on the clipboard as a bitmap and its PNG.
    private bool Copy()
    {
        try
        {
            using var fs = File.OpenRead(file);
            var frame = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
            frame.Freeze();
            bool ok = Launch.CopyImage(frame, file);
            if (!ok) host.Toast(Launch.Copied(false, ""));
            return ok;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException)
        {
            Log.Error("lab picture copy", e);
            host.Toast(Tr("그림을 읽지 못했습니다.", "Could not read the picture."));
            return false;
        }
    }

    private void Save()
    {
        var dlg = new Microsoft.Win32.SaveFileDialog { Title = Tr("PNG 저장", "Save PNG"), Filter = "PNG|*.png", DefaultExt = ".png", FileName = Path.GetFileName(Path.GetDirectoryName(file)) + ".png" };
        if (dlg.ShowDialog(host.Owner) != true) return;
        try
        {
            File.Copy(file, dlg.FileName, true);
            host.Toast(Tr("저장했습니다", "Saved"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab picture save", e);
            host.Toast(Tr("저장하지 못했습니다. 다른 위치를 고르세요.", "Could not save. Pick another location."));
        }
    }

    /// "방금", "5분 전", "3시간 전", else the date.
    private static string Ago(DateTime at)
    {
        var d = DateTime.Now - at;
        if (d < TimeSpan.FromMinutes(1)) return Tr("방금", "Just now");
        if (d < TimeSpan.FromHours(1)) return Tr($"{(int)d.TotalMinutes}분 전", $"{(int)d.TotalMinutes} min ago");
        if (d < TimeSpan.FromDays(1)) return Tr($"{(int)d.TotalHours}시간 전", $"{(int)d.TotalHours} h ago");
        return at.ToString("M/d", System.Globalization.CultureInfo.InvariantCulture);
    }
}
