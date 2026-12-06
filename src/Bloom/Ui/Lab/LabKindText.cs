using System;
using Bloom.Lab;

namespace Bloom.Ui;

/// How 디자인 실험실 names its kinds: the name (the list's headers, the bar, the cards of 새 실험), what each takes in,
/// one line on what it does, and its card's glyph (Segoe Fluent).
internal static class LabKindText
{
    public static string Name(LabKind kind) => kind switch
    {
        LabKind.ImagePrompt => Tr("그림에서 프롬프트", "Image to Prompt"),
        LabKind.TypeQa => Tr("글자 QA", "Type QA"),
        LabKind.Taste => Tr("스타일 따기", "Style Extraction"),
        LabKind.Frames => Tr("기기 프레임", "Device Frames"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Inputs(LabKind kind) => kind switch
    {
        LabKind.ImagePrompt => Tr("그림", "Picture"),
        LabKind.TypeQa => Tr("그림, 폰트 파일", "Picture, font file"),
        LabKind.Taste => Tr("URL, 그림, 영상", "URL, picture, video"),
        LabKind.Frames => Tr("캡처, 그림", "Screenshot, picture"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string About(LabKind kind) => kind switch
    {
        LabKind.ImagePrompt => Tr("레퍼런스 그림을 한 줄 프롬프트와 레이어 프롬프트 L0–L8로 바꿈", "Turns a reference picture into a one-line prompt and layer prompts L0–L8"),
        LabKind.TypeQa => Tr("글자 그림의 간격, 크기, 줄 맞춤을 재고 고칠 값을 냄", "Measures spacing, size and alignment in lettering and gives fixes"),
        LabKind.Taste => Tr("색, 글꼴, 규칙을 뽑아 캔버스 한 장으로 만듦", "Extracts colors, fonts and rules into a single canvas"),
        LabKind.Frames => Tr("캡처를 기기 프레임에 넣어 PNG로 만듦", "Places a screenshot in a device frame and exports a PNG"),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static char Glyph(LabKind kind) => kind switch
    {
        LabKind.ImagePrompt => '\uE8B9', // Photo
        LabKind.TypeQa => '\uE8D2', // Font
        LabKind.Taste => '\uE790', // Color
        LabKind.Frames => '\uE8EA', // CellPhone
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
