using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Where a picture or a video goes: a dashed area to drop a file on or click to pick one; once one is in, its thumbnail (or
/// its name and size) with 바꾸기.
internal sealed class TasteDropZone : Grid
{
    private const double ZoneHeight = 280, ThumbHeight = 190, ThumbDecodeWidth = 1200;

    private readonly Grid content = new();
    private TasteSource kind = TasteSource.Picture;
    private bool locked;

    /// A file was chosen (dropped, picked or set from outside).
    public event Action<string>? Chosen;

    public TasteDropZone()
    {
        MinHeight = ZoneHeight;
        AllowDrop = true;
        Cursor = Cursors.Hand;
        Background = Brushes.Transparent;
        Children.Add(new Rectangle
        {
            RadiusX = 12,
            RadiusY = 12,
            Stroke = Theme.P.EdgeStrong,
            StrokeThickness = 1.5,
            StrokeDashArray = [4, 4],
            Fill = Theme.P.Card,
            IsHitTestVisible = false,
        });
        Children.Add(content);
        Drop += (_, e) =>
        {
            if (locked || !e.Data.GetDataPresent(DataFormats.FileDrop)) return;
            var files = (string[])e.Data.GetData(DataFormats.FileDrop)!;
            if (TasteMedia.First(files, kind) is { } file) Set(file);
            e.Handled = true;
        };
        MouseLeftButtonUp += (_, e) =>
        {
            if (!locked) Pick();
            e.Handled = true;
        };
        Draw();
    }

    /// The file in the zone, or null.
    public string? Selected { get; private set; }

    /// Picture or video; a file of the other kind is dropped.
    public void SetKind(TasteSource kind)
    {
        if (this.kind == kind) return;
        this.kind = kind;
        Selected = null;
        Draw();
    }

    /// Takes `file` (it must be of the zone's kind) and tells Chosen.
    public void Set(string file)
    {
        if (TasteMedia.Kind(file) != kind) return;
        Selected = file;
        Draw();
        Chosen?.Invoke(file);
    }

    public void Lock(bool on)
    {
        locked = on;
        Cursor = on ? Cursors.Arrow : Cursors.Hand;
        Opacity = on ? 0.6 : 1;
    }

    private void Pick()
    {
        var dlg = new Microsoft.Win32.OpenFileDialog { Filter = TasteMedia.Filter(kind) };
        if (dlg.ShowDialog(Window.GetWindow(this)) == true) Set(dlg.FileName);
    }

    private void Draw()
    {
        content.Children.Clear();
        var column = new StackPanel { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(20) };
        bool picture = kind == TasteSource.Picture;
        if (Selected is { } file)
        {
            if (picture && ChatView.TryLoadPicture(file, (int)ThumbDecodeWidth) is { } pic)
            {
                var thumb = new Image { Source = pic, Stretch = Stretch.Uniform, MaxHeight = ThumbHeight, HorizontalAlignment = HorizontalAlignment.Center };
                column.Children.Add(new SmoothBorder { Role = () => Radii.Control(8), Child = thumb, ClipToBounds = true, HorizontalAlignment = HorizontalAlignment.Center });
            }
            else column.Children.Add(Center(Theme.Glyph(picture ? G.Camera : G.Video, 28, Theme.P.TextDim)));
            var name = Theme.T(System.IO.Path.GetFileName(file), 13, Theme.P.Text, Theme.Medium, true);
            name.MaxWidth = 420;
            name.Margin = new Thickness(0, 12, 0, 2);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(name);
            column.Children.Add(Center(Theme.T(Size(file), 11.5, Theme.P.TextFaint, Theme.Regular, false)));
            column.Children.Add(Center(TasteButton.Small(G.Refresh, Tr("바꾸기", "Change"), () => { if (!locked) Pick(); }), 12));
        }
        else
        {
            column.Children.Add(Center(Theme.Glyph(picture ? G.Camera : G.Video, 28, Theme.P.TextDim)));
            var title = Theme.T(picture ? Tr("그림 끌어다 놓기", "Drop a picture here") : Tr("영상 끌어다 놓기", "Drop a video here"), 14, Theme.P.Text, Theme.Semi, false);
            title.Margin = new Thickness(0, 12, 0, 4);
            title.HorizontalAlignment = HorizontalAlignment.Center;
            column.Children.Add(title);
            string how = picture ? Tr("붙여넣기 Ctrl+V · ", "Paste with Ctrl+V · ") : "";
            column.Children.Add(Center(Theme.T(how + TasteMedia.Names(kind), 12, Theme.P.TextFaint, Theme.Regular, false)));
            column.Children.Add(Center(TasteButton.Small(G.Folder, Tr("파일 고르기", "Choose a file"), () => { if (!locked) Pick(); }), 14));
        }
        content.Children.Add(column);
    }

    private static string Size(string file)
    {
        try
        {
            double mb = new FileInfo(file).Length / 1048576.0;
            return mb >= 1 ? $"{mb:0.#} MB" : $"{Math.Max(1, new FileInfo(file).Length / 1024)} KB";
        }
        catch (IOException)
        {
            return "";
        }
    }

    private static FrameworkElement Center(FrameworkElement e, double top = 0)
    {
        e.HorizontalAlignment = HorizontalAlignment.Center;
        e.Margin = new Thickness(0, top, 0, 0);
        return e;
    }
}
