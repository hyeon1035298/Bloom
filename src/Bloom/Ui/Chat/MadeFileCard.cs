using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Automation;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// A file an AI made: its icon (a picture small), its name, how large it is, and 열기, 저장, 폴더 at its foot.
internal sealed class MadeFileCard : SmoothBorder
{
    public const double Least = 111;

    private const double Icon = 38, IconGap = 14, PictureWide = 58, NameText = TextSize.Row, NameLine = 19, About = 12, AboutLine = 18, KeyGap = 6, KeysAbove = 14;

    private readonly TextBlock about;
    private readonly SmoothBorder save;
    private readonly string detail;
    private bool failed;

    public MadeFileCard(string path, MadePicture? picture)
    {
        MinHeight = Least;
        Background = Theme.P.Pane;
        BorderBrush = Theme.P.CardLine;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Block;
        Padding = new Thickness(13, 13, 13, 13);
        ToolTip = Path.GetFileName(path);
        var all = new DockPanel();
        var keys = new WrapPanel { Margin = new Thickness(0, KeysAbove - KeyGap, -KeyGap, 0) };
        Key(Tr("열기", "Open"), () => ChatView.OpenMade(path));
        save = Key(Tr("저장", "Save"), () => SaveCopy(path));
        Key(Tr("폴더에서 보기", "Show in folder"), () => Launch.Reveal(path));
        DockPanel.SetDock(keys, Dock.Bottom);
        all.Children.Add(keys);

        var head = new DockPanel { VerticalAlignment = VerticalAlignment.Top };
        FrameworkElement mark = picture is null ? Icons.Build(IconSpec.Shell(path), Icon) : Small(picture);
        mark.VerticalAlignment = VerticalAlignment.Center;
        mark.Margin = new Thickness(0, 0, picture is null ? IconGap : IconGap - 2, 0);
        head.Children.Add(mark);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var name = Theme.T(Path.GetFileName(path), NameText, Theme.P.Text, Theme.Medium);
        name.LineHeight = NameLine;
        words.Children.Add(name);
        detail = Says(path, picture);
        about = Theme.T(detail, About, Theme.P.TextFaint);
        about.LineHeight = AboutLine;
        words.Children.Add(about);
        head.Children.Add(words);
        all.Children.Add(head);
        Child = all;

        SmoothBorder Key(string label, Action click)
        {
            var key = ActionButton.Make(label, false, click);
            key.Margin = new Thickness(0, KeyGap, KeyGap, 0);
            ((InvokeBorder)key).TakeKeyboard();
            keys.Children.Add(key);
            return key;
        }
    }

    private static string Says(string path, MadePicture? picture)
    {
        if (picture is not null) return Tr($"{picture.Width} x {picture.Height}, AI 생성 이미지", $"{picture.Width} x {picture.Height}, AI-generated image");
        return ChatView.MadeLength(path) is { } length ? Tr($"{Engine.Size(length)}, AI 생성 파일", $"{Engine.Size(length)}, AI-generated file")
            : Tr("파일이 없습니다. 다시 생성하거나 위치를 확인하세요.", "File not found. Generate it again or check its location.");
    }

    /// The small picture's place on the card; null for a file that is none.
    public MadePlace? Place { get; private set; }

    private SmoothBorder Small(MadePicture picture)
    {
        var view = new SmoothBorder { Width = PictureWide, Height = Icon, Role = () => Radii.Key };
        RenderOptions.SetBitmapScalingMode(view, BitmapScalingMode.HighQuality);
        Place = new MadePlace(view, picture, new Size(PictureWide, Icon), covers: true,
            pixels => view.Background = pixels is null ? null : new ImageBrush(pixels) { Stretch = Stretch.UniformToFill });
        return view;
    }

    /// 저장: a copy where the user picks (Downloads first).
    private void SaveCopy(string path)
    {
        var dlg = new Microsoft.Win32.SaveFileDialog
        {
            Title = Tr("파일 저장", "Save File"),
            FileName = Path.GetFileName(path),
            InitialDirectory = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads"),
        };
        if (dlg.ShowDialog() == true) SaveTo(path, dlg.FileName);
    }

    private void SaveTo(string path, string destination)
    {
        try
        {
            AtomicFile.Copy(path, destination);
            if (failed) Markdown.Toast(this, Tr("저장됨", "Saved"));
            failed = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("save made file", e);
            failed = true;
            Markdown.Toast(this, Tr("파일을 저장하지 못했습니다. 저장 위치와 권한을 확인하고 다시 시도하세요.", "Could not save the file. Check the destination and permissions, then try again."));
        }
        about.Text = failed ? Tr("저장하지 못했습니다", "Could not save") : detail;
        about.Foreground = failed ? Theme.P.Warn : Theme.P.TextFaint;
        string label = failed ? Tr("다른 위치에 저장", "Save Elsewhere") : Tr("저장", "Save");
        ((TextBlock)save.Child).Text = label;
        AutomationProperties.SetName(save, label);
    }
}
