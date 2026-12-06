using System;
using System.Linq;

namespace Bloom.Lab;

/// A LabKind's folder name.
internal static class LabKinds
{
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
