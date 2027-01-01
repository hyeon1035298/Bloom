using Bloom.Core;

namespace Bloom.Ui;

/// What is picked for the home's AI usage, one choice beside the other: the shape an account has, how the accounts stand, and
/// with the gauge whether `Every` limit has one or the main one alone, the others in small words where there is room.
internal readonly record struct UsageLook(UsageShape Shape, UsageLayout Layout = UsageLayout.Auto, bool Every = false)
{
    /// The one the settings name now.
    public static UsageLook Now => new(UsageShapes.Now, UsageLayouts.Now, Settings.Current.UsageEveryLimit);
}
