using System.Windows.Media;
using Bloom.Core;

namespace Bloom.Ui;

/// The colour a gauge and its figure warn in.
internal static class FullnessInk
{
    /// Null: nothing to warn of, and each keeps the ink it has where it stands.
    public static SolidColorBrush? Ink(this Fullness level) => level switch
    {
        Fullness.Full => Theme.P.Danger,
        Fullness.High => Theme.P.Warn,
        _ => null,
    };
}
