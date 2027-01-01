namespace Bloom.Ui;

/// What becomes of a click that closes something by falling beside it (OutsidePress.Closes).
internal enum OutsideClick
{
    /// It closes the card and does nothing else, as beside a menu.
    UsedUp,

    /// It closes the panel as it goes down and is then an ordinary click on what it is on.
    GoesOn,

    /// It is an ordinary click on what it is on, and closes the field after that (closing it draws anew what it is on).
    GoesFirst,
}
