namespace Bloom.Ui;

/// Where a SetupRow stands.
internal enum SetupPlace
{
    /// On a card of its own, with its own button.
    Card,

    /// On a card in SetupList: a missing tool is ticked, and installed with the others ticked.
    List,

    /// On a line of the settings, which has the plane.
    Line,

    /// On a low card with the name, the state and the button alone: the first setup's last page.
    Brief,
}
