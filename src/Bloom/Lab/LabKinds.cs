using System;
using System.Linq;

namespace Bloom.Lab;

/// A LabKind's folder name and its name.
internal static class LabKinds
{
    /// The English names of the skills each kind comes from, shown untranslated in every language (the lab's lists and
    /// bar, a board's lab bundles).
    public static string Name(this LabKind kind) => kind switch
    {
        LabKind.ImagePrompt => "Image to Prompt",
        LabKind.TypeQa => "Type QA",
        LabKind.Taste => "Extract Taste",
        LabKind.Frames => "Device Frames",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static string Key(this LabKind kind) => kind switch
    {
        LabKind.ImagePrompt => "image-prompt",
        LabKind.TypeQa => "type-qa",
        LabKind.Taste => "taste",
        LabKind.Frames => "frames",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };

    public static LabKind? FromKey(string key) =>
        Enum.GetValues<LabKind>().Cast<LabKind?>().FirstOrDefault(k => k!.Value.Key() == key);
}
