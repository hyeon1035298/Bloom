using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.App;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// A picture drawn from the prompts: the picture, "이미지 1, ChatGPT" and how long ago, and under them 복사 and PNG 저장. A
/// click on the picture opens it.
internal sealed class DrawnPictureCard : StackPanel
{
    private const double PictureHeight = 280, PictureWidthMax = 240;

    /// The picture is decoded no wider than the card shows it at 200 % display scaling.
    private const int DecodeWidth = (int)(PictureWidthMax * 2);

    private readonly string file;
    private readonly ILabHost host;

    public DrawnPictureCard(LabSession session, LabResult result, ILabHost host)
    {
        this.host = host;
        file = Path.Combine(session.Folder, result.Path);
        var picture = new ReferencePicture(file, DecodeWidth) { Cursor = Cursors.Hand, HorizontalAlignment = HorizontalAlignment.Left, MaxHeight = PictureHeight, MaxWidth = PictureWidthMax };
        picture.MouseLeftButtonUp += (_, e) =>
        {
            host.Open(file);
            e.Handled = true;
        };
        Children.Add(picture);
        string label = Tr($"이미지 {result.Round}", $"Picture {result.Round}");
        var caption = new Grid { Margin = new Thickness(0, 7, 0, 0), HorizontalAlignment = HorizontalAlignment.Left };
        picture.SizeChanged += (_, _) => caption.Width = picture.ActualWidth; // the line is as wide as the picture
        caption.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        caption.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        caption.Children.Add(Theme.T(result.Note is { Length: > 0 } ? $"{label}, {result.Note}" : label, 11.5, Theme.P.TextDim, Theme.Regular));
        var ago = Theme.T(Engine.Ago(File.Exists(file) ? File.GetLastWriteTime(file) : DateTime.Now), 11.5, Theme.P.TextFaint, Theme.Regular, false);
        Grid.SetColumn(ago, 1);
        caption.Children.Add(ago);
        Children.Add(caption);
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(-10, 4, 0, 0) };
        tools.Children.Add(LabGhostButton.Copying(Tr("복사", "Copy"), () => LabClipboard.Picture(host, file)));
        tools.Children.Add(new LabGhostButton(G.Save, Tr("PNG 저장", "Save PNG"), Save));
        Children.Add(tools);
    }

    private void Save()
    {
        if (LabFileDialog.SavePng(host.Owner, Tr("PNG 저장", "Save PNG"), Path.GetFileName(Path.GetDirectoryName(file)) + ".png") is not { } target) return;
        try
        {
            File.Copy(file, target, true);
            host.Toast(Tr("저장됨", "Saved"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Log.Error("lab picture save", e);
            host.Toast(Tr("저장하지 못했습니다. 다른 위치를 고르세요.", "Could not save. Pick another location."));
        }
    }
}
