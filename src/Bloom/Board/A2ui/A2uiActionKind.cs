namespace Bloom.Board.A2ui;

/// What pressing a control does.
internal enum A2uiActionKind
{
    /// Nothing (a value function used as an action, or openUrl with an empty URL).
    None,

    /// An `action` message to the agent that made the surface (A2uiNodeAction.ToMessage).
    SendToAgent,

    /// Open an http or https link (A2uiNodeAction.Url).
    OpenUrl,

    /// Copy text to the clipboard (A2uiNodeAction.Text).
    CopyText,

    /// Replace the data model (A2uiNodeAction.Data), from setValue or toggleValue.
    DataChange,
}
