using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// Device Frames before its start: the place for the capture on the canvas, and at the right the AI that gives the
/// first draft, and 시작.
internal sealed class FramesStartPage
{
    private readonly LabSession session;
    private readonly ILabHost host;
    private readonly StudioProps page;

    /// 시작 was pressed with a picture in.
    public event Action? StartRequested;

    /// A picture was put in or changed.
    public event Action? PictureChanged;

    public FramesStartPage(LabSession session, ILabHost host, StudioProps page)
    {
        this.session = session;
        this.host = host;
        this.page = page;
        Paint();
    }

    /// The file picker's title for the picture to frame.
    public static string PickTitle => Tr("틀에 넣을 이미지", "Picture to frame");

    /// The picture waiting, or null.
    public string? Picture { get; private set; }

    public FrameworkElement Place() => new StudioDrop(StudioLook.PictureGlyph, Tr("캡처를 여기로 끌어다 놓기", "Drop a capture here"), StudioDrop.Paste, files => files.Any(PictureFiles.IsPicture), Take, Pick);

    /// Takes the first of `files` that is a picture; false when none is.
    public bool Take(IReadOnlyList<string> files)
    {
        if (PictureFiles.Only(files).FirstOrDefault() is not { } path) return false;
        Picture = path;
        Paint();
        PictureChanged?.Invoke();
        return true;
    }

    private void Pick()
    {
        if (LabFileDialog.Open(host.Owner, PickTitle, PictureFiles.Filter) is { } path) Take([path]);
    }

    private void Paint()
    {
        page.Clear().Title(LabKindText.Name(LabKind.Frames), null, Picture is null ? null : StudioLook.Key(StudioLook.PictureGlyph, Tr("이미지 바꾸기", "Change picture"), _ => Pick()));
        page.Section("AI", null, new StudioAiField(session, host));
        page.Foot(StudioPages.Start(Picture is null ? Tr("이미지를 놓으면 시작할 수 있습니다", "Add a picture to start") : null, () => StartRequested?.Invoke(),
            Tr("AI가 이미지에 어울리는 기기와 배경을 먼저 고릅니다", "The AI first picks a device and a background for the picture")));
    }
}
