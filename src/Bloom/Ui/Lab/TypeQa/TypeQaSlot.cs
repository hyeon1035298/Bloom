using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// One input file of the start panel: a dashed place to drop or pick a glyph picture (or a font file), then the picture
/// itself with its name, its pixel size and 바꾸기.
internal sealed class TypeQaSlot : Grid
{
    private static readonly string[] FontTypes = [".ttf", ".otf", ".ttc", ".woff", ".woff2"];

    /// Segoe Fluent Icons: Font, Photo.
    private const char FontIcon = '', PictureIcon = '';

    private const int PreviewDecodeWidth = 1400;
    private const double EmptyHeight = 300, PictureMaxHeight = 360;

    private readonly bool font;
    private readonly string title, drop;

    public string? File { get; private set; }

    /// The pixel size of the picture shown (0 × 0 for a font or before one is set).
    public (int W, int H) Size { get; private set; }

    public event Action? Changed;

    /// `title`: what the place holds (the file dialog's title); `drop`: its line while empty.
    public TypeQaSlot(string title, string drop, bool font, string? file)
    {
        this.title = title;
        this.drop = drop;
        this.font = font;
        LabDrop.Wire(this, files => files.Count > 0 && Takes(files[0]), files =>
        {
            Set(files[0]);
            return true;
        });
        Set(file, false);
    }

    /// Whether a file of this name fits this place.
    public bool Takes(string path) => font ? FontTypes.Contains(Path.GetExtension(path).ToLowerInvariant()) : PictureFiles.IsPictureName(path);

    public void Set(string? file, bool raise = true)
    {
        File = file is not null && System.IO.File.Exists(file) ? file : null;
        Children.Clear();
        if (File is null) Empty();
        else if (font) Font(File);
        else Picture(File);
        if (raise) Changed?.Invoke();
    }

    private void Pick()
    {
        string fonts = string.Join(";", FontTypes.Select(t => "*" + t));
        string filter = font ? Tr("폰트 파일", "Font files") + $" ({fonts})|{fonts}" : PictureFiles.Filter;
        if (LabFileDialog.Open(Window.GetWindow(this), title, filter) is { } file) Set(file);
    }

    private void Empty()
    {
        Size = (0, 0);
        var stack = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        var icon = Theme.Glyph(font ? FontIcon : PictureIcon, 22, Theme.P.TextDim);
        icon.Margin = new Thickness(0, 0, 0, 10);
        stack.Children.Add(icon);
        var head = Theme.T(drop, 14, Theme.P.Text, Theme.Semi, false);
        head.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(head);
        var sub = Theme.T(font ? "TTF OTF TTC WOFF WOFF2" : Tr("PNG, JPG 한 장, 원본 크기 그대로", "One PNG or JPG at original size"), TypeQaLook.Small, Theme.P.TextFaint, Theme.Regular, false);
        sub.HorizontalAlignment = HorizontalAlignment.Center;
        sub.Margin = new Thickness(0, 4, 0, 14);
        stack.Children.Add(sub);
        var pick = TypeQaLook.Button(Tr("파일 고르기", "Choose file"), Pick, 28);
        pick.HorizontalAlignment = HorizontalAlignment.Center;
        stack.Children.Add(pick);
        var plate = new Border { Background = Theme.P.Well, CornerRadius = Radii.Card(TypeQaLook.CardRadius), MinHeight = EmptyHeight };
        Children.Add(plate);
        Children.Add(HomeViews.Dashes(Theme.P.EdgeStrong));
        Children.Add(stack);
    }

    private void Picture(string file)
    {
        var pic = PictureFiles.Load(file, PreviewDecodeWidth);
        Size = PictureFiles.Size(file);
        var stack = new StackPanel();
        if (pic is not null)
        {
            var image = new Image { Source = pic, Stretch = Stretch.Uniform, MaxHeight = PictureMaxHeight, HorizontalAlignment = HorizontalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            stack.Children.Add(new Border { Child = image, Background = Theme.P.Well, CornerRadius = Radii.Card(8), Padding = new Thickness(10), ClipToBounds = true });
        }
        stack.Children.Add(NameRow(Path.GetFileName(file), Size.W > 0 ? $"{Size.W} × {Size.H}" : ""));
        Children.Add(TypeQaLook.Card(stack, new Thickness(12)));
    }

    private void Font(string file)
    {
        Size = (0, 0);
        var stack = new StackPanel();
        var sample = Theme.T("Aa 가", 40, Theme.P.TextDim, Theme.Regular, false);
        sample.HorizontalAlignment = HorizontalAlignment.Center;
        sample.Margin = new Thickness(0, 24, 0, 24);
        stack.Children.Add(sample);
        stack.Children.Add(NameRow(Path.GetFileName(file), Path.GetExtension(file).TrimStart('.').ToUpperInvariant()));
        Children.Add(TypeQaLook.Card(stack, new Thickness(12)));
    }

    private Grid NameRow(string name, string detail)
    {
        var row = new Grid { Margin = new Thickness(2, 10, 0, 0) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Theme.T(name, TypeQaLook.Body, Theme.P.Text, Theme.Medium));
        if (detail.Length > 0) words.Children.Add(Theme.T(detail, 11.5, Theme.P.TextFaint, Theme.Regular));
        row.Children.Add(words);
        var change = TypeQaLook.Button(Tr("바꾸기", "Change"), Pick, 28);
        SetColumn(change, 1);
        row.Children.Add(change);
        return row;
    }
}
