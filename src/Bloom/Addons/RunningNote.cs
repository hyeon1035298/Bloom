namespace Bloom.Addons;

/// What a running add-on's line adds: it runs on symbols ported from an older Windows build until Microsoft publishes
/// the real ones, some of its modules stayed unhooked (a required symbol of theirs is missing), or it could not go into
/// explorer at all and its own taskbar stands in.
internal enum RunningNote
{
    None,
    Ported,
    Degraded,
    StandIn,
}
