using System.Collections.Generic;

namespace Bloom.Core;

/// The stretch of an edge that moves together, at its new place. A line down the page (Upright) is at a track, from one
/// module to another; one across it is at a module, from one track to another. Keys are those touching the stretch.
internal sealed record HomeLine(bool Upright, int At, int From, int To, IReadOnlyList<string> Keys)
{
    /// How near the hand comes to another line to catch it, in dip.
    public const double Near = 10;

    /// A block on a line met by this one, for the name by the hand.
    public string? Caught { get; init; }
}
