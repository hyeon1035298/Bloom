using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;

namespace Bloom.Ui;

/// A tool on 모두 보기, which is also the place to drop what it works on: files start a new job with them in it, Extract
/// Taste takes an address too, a click opens an empty one.
internal sealed class StudioToolCard : StudioButton
{
    private const double Pad = 8, ArtHeight = 116;

    public StudioToolCard(LabKind kind, IStudioOwner owner)
    {
        Role = () => Radii.Block;
        Look = _ => Paint();
        BorderThickness = new Thickness(1.5);
        BorderBrush = Brushes.Transparent;
        Padding = new Thickness(Pad - 1.5, Pad - 1.5, Pad - 1.5, 9);
        Cursor = Cursors.Hand;
        ToolTip = Core.Hangul.KeepAll(LabKindText.About(kind));
        var col = new StackPanel();
        col.Children.Add(new StudioToolArt(kind) { Height = ArtHeight });
        var name = ToolWords.Name(LabKindText.Name(kind), current: true);
        name.Margin = new Thickness(2, 11, 2, 0);
        col.Children.Add(name);
        var what = ToolWords.Detail(Here(kind));
        what.ToolTip = what.Text;
        what.Margin = new Thickness(2, 1, 2, 0);
        col.Children.Add(what);
        Child = col;

        MouseEnter += (_, _) => Paint();
        MouseLeave += (_, _) => Paint();
        Bind(() => owner.NewJob(kind), name.Text);
        void Lit(bool on) => BorderBrush = on ? StudioInk.Mark : Brushes.Transparent;
        LabDrop.Wire(this, files => LabHomeBlocks.Takes(kind, files), files =>
        {
            owner.NewJob(kind, files);
            return true;
        }, Lit);
        if (kind != LabKind.Taste) return;
        // an address dragged from a browser's bar or a page
        DragOver += (_, e) =>
        {
            if (Address(e) is null) return;
            e.Effects = IncomingDrop.Effect(e.AllowedEffects);
            Lit(e.Effects != DragDropEffects.None);
            e.Handled = true;
        };
        Drop += (_, e) =>
        {
            if (e.Handled || Address(e) is not { } address) return;
            Lit(false);
            e.Effects = IncomingDrop.Effect(e.AllowedEffects);
            if (e.Effects != DragDropEffects.None) owner.NewJob(kind, null, address);
            e.Handled = true;
        };
    }

    private void Paint() => Background = ButtonLook.Tile(false, IsMouseOver);

    private static string? Address(DragEventArgs e) =>
        IncomingDrop.HasFiles(e.Data) ? null : LabHomeBlocks.Address(IncomingDrop.Read(e.Data, DataFormats.UnicodeText) as string);

    /// What is dropped on it.
    private static string Here(LabKind kind) => kind switch
    {
        LabKind.ImagePrompt => Tr("이미지를 여기로", "Drop a picture here"),
        LabKind.TypeQa => Tr("글자 이미지나 폰트를 여기로", "Drop lettering or a font here"),
        LabKind.Taste => Tr("주소를 붙여넣거나 이미지를 여기로", "Paste an address or drop a picture"),
        LabKind.Frames => Tr("캡처를 여기로", "Drop a screenshot here"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
