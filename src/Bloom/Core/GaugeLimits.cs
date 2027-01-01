namespace Bloom.Core;

/// How much of something, in percent used, is a lot of it and how much is as good as all. Every card, bar and figure warns
/// from these, whatever its style and whether it tells what is used or what is left.
internal static class GaugeLimits
{
    private const double HighUsage = 80, FullUsage = 90, HighContext = 65, FullContext = 80, FullDisk = 90;

    /// A limit of an AI account.
    public static Fullness OfUsage(double used) => At(used, HighUsage, FullUsage);

    /// What a model keeps of the conversation: it answers worse well before there is no room left.
    public static Fullness OfContext(double used) => At(used, HighContext, FullContext);

    /// A drive, which may well be kept rather full.
    public static Fullness OfDisk(double used) => At(used, FullDisk, FullDisk);

    private static Fullness At(double used, double high, double full) => used >= full ? Fullness.Full : used >= high ? Fullness.High : Fullness.Fine;
}
