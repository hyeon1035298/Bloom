namespace Bloom.Ui;

/// Where a segmented choice stands (Segmented).
internal enum SegmentedForm
{
    /// On a card or a page of a window: the options in a faint well.
    Well,

    /// In a header over a list or a chart: no well, small options with only the chosen one on a plane.
    Plain,

    /// In the launcher's search line: as Plain, the size of the line's other chips.
    Bar,

    /// Over a list whose groups it names: as Bar, side by side with no room between them.
    Tabs,

    /// The same where nothing but the options is on the ground: each on a plate of its own, the chosen one filled.
    Chips,

    /// On a line of the settings and beside a settings page's name: the well, larger, in plain words.
    Line,
}
