namespace Bloom.Search;

/// What became of something asked of an open window.
internal enum WindowAnswer
{
    Done,
    /// It closed, or its app put it away (into the tray).
    Gone,
    /// Windows does not let Bloom change it: its program runs as administrator.
    Refused,
    /// Still open, but on another virtual desktop. Only an explicit request may follow it there.
    OtherDesktop,
    /// A move to another display has nowhere to go.
    SingleDisplay,
}
