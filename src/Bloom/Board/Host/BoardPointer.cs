namespace Bloom.Board.Host;

/// A participant's pointer on the cursor channel: its place on the board and, while its laser is pressed, the number of
/// that press (the sender counts its own presses; the dots of one press are joined into one trail). Laser null: a
/// plain pointer.
internal readonly record struct BoardPointer(double X, double Y, int? Laser);
