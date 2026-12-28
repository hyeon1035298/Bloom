namespace Bloom.Addons;

/// What an add-on's host does (addon.json host.kind).
internal enum AddonHostKind
{
    /// Injects a runtime DLL into explorer (the taskbar and widget add-ons); also what a missing kind means.
    Inject,

    /// A program of its own that injects nothing: it reports through host-state.json alone.
    Service,
}
