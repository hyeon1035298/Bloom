namespace Bloom.Ui;

/// What the mini player's window is made of (PlayerBoard), in the order it is drawn.
internal enum PlayerPart
{
    /// Under the song and its keys, and a hairline between two parts of it or over the foot of the lists.
    Sheet,
    Rule,
    /// The song's cover.
    Art,
    Play,
    Previous,
    Next,
    /// The top line: from the queue back to the song, where it plays, the window's own buttons.
    Back,
    Source,
    Window,
    Title,
    Artist,
    /// "1:14 / 3:32", where the rail has no room for its times.
    Time,
    /// Why nothing plays, or what was skipped.
    Note,
    /// The way to a song while there is none.
    Find,
    Shuffle,
    Queue,
    /// Gives its row to the slider where that has no room of its own.
    Volume,
    Output,
    Repeat,
    /// The volume being set, and in words.
    Slider,
    Level,
    /// The song's position along a rail, with the time played and the song's length at its ends.
    Bar,
    Clock,
    Left,
    /// Which list is shown, how much is in it, what empties it, and the list.
    Tabs,
    Count,
    Clear,
    List,
    /// The sign before the slider, and what the sound comes out of.
    Sound,
    Device,
}
