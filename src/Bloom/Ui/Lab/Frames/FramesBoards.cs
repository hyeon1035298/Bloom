using System.Collections.Generic;
using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// Device Frames' artboards: the capture and, beside it, the capture in its device as it will be saved, drawn again when
/// a setting changes; under a wide device's the capture stands below. Before there is a result, the capture alone.
internal sealed class FramesBoards(StudioCanvas canvas)
{
    public const string ResultId = "result";
    private const string CaptureId = "capture";

    /// The result's longer side on the canvas; the capture's height beside it, or below it, as a share of the result's;
    /// the room between the two, and above the lower one for its name.
    private const double Long = 1000, ShareBeside = 0.78, ShareBelow = 0.5, Beside = 78, Above = 110;

    /// A result wider than this for its height has the capture below it.
    private const double Wide = 1.1;

    private StudioPicture? capture, result;
    private StudioBoard? framed;
    private FramesCapture? source;
    private FramesSettings settings = new();

    public void ShowCapture(FramesCapture of)
    {
        framed = null;
        result = null;
        Lay([Capture(of)]);
    }

    /// The capture with the frame `s` round it.
    public void Show(FramesCapture of, FramesSettings s)
    {
        settings = s;
        var size = DeviceFrameRenderer.OutputSize(s.Spec, s.Turned, s.ToOptions(s.OutputWidth));
        int width = (int)size.Width, height = (int)size.Height;
        var board = Capture(of);
        if (result is null) result = new StudioPicture(wide => source?.Draw(settings, wide), width, height);
        else result.Redraw(width, height);
        double scale = Long / (width > height ? width : height);
        framed = new StudioBoard { Id = ResultId, Name = s.Spec.Label, Note = result.SizeText, Width = width, Height = height, Scale = scale, Picture = result, Clear = s.IsTransparent };
        bool below = (double)width / height > Wide;
        if (board.Height > 0) board.Scale = height * scale * (below ? ShareBelow : ShareBeside) / board.Height;
        if (below) board.Y = framed.Place.Height + Above;
        else framed.X = board.Place.Width + Beside;
        Lay(below ? [framed, board] : [board, framed]);
    }

    private StudioBoard Capture(FramesCapture of)
    {
        if (source?.File != of.File) capture = new StudioPicture(of.File);
        source = of;
        return new StudioBoard { Id = CaptureId, Name = Tr("캡처", "Capture"), Note = capture!.SizeText, Width = of.Width, Height = of.Height, Scale = of.Height > 0 ? Long / of.Height : 1, Picture = capture };
    }

    private void Lay(List<StudioBoard> boards) => canvas.Show(boards, framed);

    /// The frame round the result, or none.
    public void Frame(bool on) => canvas.Select(on && framed is { } b ? new StudioSelection(b, new Rect(0, 0, b.Width, b.Height)) : null);
}
