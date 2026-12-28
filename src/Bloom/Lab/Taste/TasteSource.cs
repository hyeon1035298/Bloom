using System;

namespace Bloom.Lab;

/// What a Extract Taste run starts from.
internal enum TasteSource
{
    Url,
    Picture,
    Video,
}

/// The names the source kinds are kept under in LabSession.Options.
internal static class TasteSources
{
    /// The options a session keeps its source's kind and its address under.
    public const string OptionKey = "source", AddressKey = "address";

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
