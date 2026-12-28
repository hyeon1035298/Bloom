using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// The picture on a capture's card (NoticeWindow): dragged from here it goes into another app, as its file and as a
/// picture. A press that doesn't become a drag stays the card's own click.
internal sealed class NoticePictureView : SmoothBorder
{
    private readonly NoticePicture picture;
    private Point? pressed;

    /// It is being dragged: the card stays up meanwhile.
    public bool Holding { get; private set; }

    /// The drag began, and it ended.
    public event Action? Held, Released;

    public NoticePictureView(NoticePicture picture)
    {
        this.picture = picture;
        Width = NoticePicture.Width;
        Height = NoticePicture.Height;
        Role = () => Radii.Raised;
        var brush = new ImageBrush(picture.Thumb) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
        RenderOptions.SetBitmapScalingMode(brush, BitmapScalingMode.HighQuality);
        Background = brush;
        BorderBrush = Theme.P.Line;
        BorderThickness = new Thickness(1);
        VerticalAlignment = VerticalAlignment.Center;
        ToolTip = Tr("다른 앱으로 끌어다 넣을 수 있습니다", "Drag it into another app");
        MouseLeftButtonDown += (_, e) =>
        {
            pressed = e.GetPosition(this);
            CaptureMouse(); // a quick pull leaves the picture before it counts as a drag
        };
        MouseLeftButtonUp += (_, _) => Let();
        LostMouseCapture += (_, _) => pressed = null;
        MouseMove += (_, e) =>
        {
            if (pressed is not { } from || e.LeftButton != MouseButtonState.Pressed) return;
            var by = e.GetPosition(this) - from;
            if (Math.Abs(by.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(by.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            Let();
            Drag();
        };
    }

    private void Let()
    {
        pressed = null;
        if (IsMouseCaptured) ReleaseMouseCapture();
    }

    private void Drag()
    {
        if (Launch.PictureToDrag(picture.File, picture.Copy) is not { } data) return; // its file was deleted since
        Holding = true;
        Held?.Invoke();
        try
        {
            DragDrop.DoDragDrop(this, data, DragDropEffects.Copy);
        }
        catch (Exception e) when (e is COMException or InvalidOperationException)
        {
            Log.Error("notice drag", e); // the app it was dropped on failed to take it
        }
        finally
        {
            Holding = false;
            Released?.Invoke();
        }
    }
}
