using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.Lab;

namespace Bloom.Ui;

/// Image to Prompt before its start: the place for the reference picture on the canvas, and at the right the AI, how
/// often Claude redraws, an example prompt (optional) and 시작. It holds what was entered; the view takes it when 시작
/// is pressed.
internal sealed class PromptStart
{
    private const double ExampleHeight = 132;

    private readonly LabSession session;
    private readonly ILabHost host;
    private readonly StudioProps page;
    private StudioText? example;

    public PromptStart(LabSession session, ILabHost host, StudioProps page)
    {
        this.session = session;
        this.host = host;
        this.page = page;
        Paint();
    }

    /// 시작 was pressed with a reference in.
    public event Action? StartRequested;

    /// A reference was put in or changed.
    public event Action? ReferenceChanged;

    public string? Reference { get; private set; }

    public string Example => example?.Text ?? "";

    /// The empty canvas's place for the picture.
    public FrameworkElement Place() => new StudioDrop(StudioLook.PictureGlyph, Tr("이미지를 여기로 끌어다 놓기", "Drop a picture here"), StudioDrop.Paste, HasPicture, SetReference, Pick);

    /// Takes the first picture of `files` as the reference; false when none is one.
    public bool SetReference(IReadOnlyList<string> files)
    {
        if (files.FirstOrDefault(PictureFiles.IsPicture) is not { } file) return false;
        Reference = file;
        Paint();
        ReferenceChanged?.Invoke();
        return true;
    }

    private static bool HasPicture(IReadOnlyList<string> files) => files.Any(PictureFiles.IsPicture);

    private void Pick()
    {
        if (LabFileDialog.Open(host.Owner, Tr("레퍼런스 이미지", "Reference picture"), PictureFiles.Filter) is { } file) SetReference([file]);
    }

    private void Paint()
    {
        var change = Reference is null ? null : StudioLook.Key(StudioLook.PictureGlyph, Tr("이미지 바꾸기", "Change picture"), _ => Pick());
        page.Clear().Title(LabKindText.Name(LabKind.ImagePrompt), null, change);
        page.Section("AI", null, new StudioAiField(session, host));
        page.Section(Tr("반복 횟수", "Redraws"), null, StudioProps.Line(Tr("비교해 다시 그리기", "Compare and redraw"),
            new StudioCount(session.Rounds, LabRounds.Min, LabRounds.Max, n => session.Rounds = n),
            Tr("Claude가 레퍼런스와 비교해 고쳐 그리는 횟수", "How many times Claude compares its drawing with the reference and redraws it")));
        example = new StudioText(Example, Tr("평소 쓰는 프롬프트를 붙여넣으면 그 말투에 맞춥니다", "Paste a prompt you usually use to match its style"), ExampleHeight, ExampleHeight, _ => { });
        page.Section(Tr("예시 프롬프트", "Example prompt"), StudioRow.Meta(Tr("선택", "Optional")), example);
        page.Foot(StudioPages.Start(Reference is null ? Tr("이미지를 놓으면 시작할 수 있습니다", "Add a picture to start") : null, () => StartRequested?.Invoke(),
            Tr("사진, 사람, 실제 질감에는 맞지 않습니다", "Not suited for photos, people or real textures")));
    }
}
