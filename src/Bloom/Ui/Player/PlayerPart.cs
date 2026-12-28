namespace Bloom.Ui;

/// What the mini player's window is made of (PlayerBoard), in the order it is drawn.
internal enum PlayerPart
{
    /// Under the row of keys at the dial's foot.
    Plate,
    /// The song's cover, a gauge round it, and the key in its middle.
    Art,
    Ring,
    Play,
    Previous,
    Next,
    /// The top line: from the queue back to the dial, where the song plays, the window's own buttons.
    Back,
    Source,
    Window,
    Title,
    Artist,
    /// "1:14 / 3:32".
    Time,
    /// Why nothing plays, or what was skipped.
    Note,
    /// The way to a song while there is none.
    Find,
    Shuffle,
    Queue,
    Volume,
    Output,
    Repeat,
    /// The volume being set, and in words.
    Slider,
    Level,
    /// The song's position along a line, with the time played and the time left at its ends.
    Bar,
    Clock,
    Left,
    /// Which list is shown, how much is in it, what empties it, and the list.
    Tabs,
    Count,
    Clear,
    List,
    /// What the slider under the list sets, and what the sound comes out of.
    Sound,
    Device,
}
