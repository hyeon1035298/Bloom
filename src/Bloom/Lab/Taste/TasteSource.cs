using System;

namespace Bloom.Lab;

/// What a 스타일 따기 run starts from.
internal enum TasteSource
{
    Url,
    Picture,
    Video,
}

/// The names the source kinds are kept under in LabSession.Options.
internal static class TasteSources
{
    public static string Key(this TasteSource source) => source switch
    {
        TasteSource.Url => "url",
        TasteSource.Picture => "picture",
        TasteSource.Video => "video",
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    public static TasteSource? FromKey(string? key) => key switch
    {
        "url" => TasteSource.Url,
        "picture" => TasteSource.Picture,
        "video" => TasteSource.Video,
        _ => null,
    };
}
