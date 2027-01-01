using System;
using System.Windows;
using System.Windows.Controls;

namespace Bloom.Ui;

/// A PC control on the home. Its row takes keyboard input and updates without rebuilding the block.
internal interface IHomePart
{
    /// It is pressed as a whole, and lights under the pointer; else it has parts that are.
    bool Pressed { get; }

    /// It is on, and its whole plane says so.
    bool Lit { get; }

    /// What a screen reader says of it.
    string Said { get; }

    /// Where the digit that runs it stands while Alt is held, and what that takes the place of; null: nowhere.
    (Panel Place, UIElement Over)? Digit { get; }

    /// It shows something else now.
    event Action? Updated;

    /// ← → on it while it is chosen: `steps` further up or down; false where it has nothing that moves.
    bool Step(int steps);
}
