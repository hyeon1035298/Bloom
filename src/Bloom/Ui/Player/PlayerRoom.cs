using System.Windows;

namespace Bloom.Ui;

/// What PlayerPlan lays the mini player out for: the window's size, what there is to show in it, and how large the parts that
/// go by their words came out.
internal readonly record struct PlayerRoom(double Wide, double High)
{
    /// The queue's screen, not the song's alone.
    public bool List { get; init; }

    /// In the launcher, whose own line is over it, not in a window with keys of its own.
    public bool Hosted { get; init; }

    /// Where the volume has no room of its own, the keys have given it theirs.
    public bool Loud { get; init; }

    public bool Artist { get; init; }
    public bool Time { get; init; }
    public bool Shuffle { get; init; }
    public bool Repeat { get; init; }
    public bool Volume { get; init; }
    public bool Output { get; init; }
    public bool Clear { get; init; }

    /// For what goes by its words: there is such a part, and its size is still to be found out.
    public static readonly Size There = new(1, 1);

    public Size Source { get; init; }
    public Size Window { get; init; }
    public Size Note { get; init; }
    public Size Find { get; init; }
    public Size Clock { get; init; }
    public Size Left { get; init; }
    public Size Tabs { get; init; }
    public Size Count { get; init; }
    public Size Device { get; init; }
}
