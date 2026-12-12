using System;
using System.Collections.Generic;

namespace Bloom.Ui.Board;

/// One card of the board's notice stack (BoardNoticeStack). `Key` names it: a notice with the same key takes its place
/// and BoardNoticeStack.Withdraw takes it away. `Stay` null keeps it until it is answered or closed; `Open` runs when the
/// card itself is clicked.
internal sealed record BoardNotice(string Key, char Glyph, string Title, string Text, IReadOnlyList<BoardNotice.Button> Buttons, TimeSpan? Stay, Action? Open = null)
{
    /// A button on the card: the card goes away once it is clicked.
    internal sealed record Button(string Label, bool Primary, bool Enabled, Action Run);
}
