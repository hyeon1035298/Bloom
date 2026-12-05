using Bloom.Native;

namespace Bloom.Ui;

/// Whether the pointer has really moved since a menu opened. A list laid out under a pointer at rest raises MouseEnter
/// on the row that lands there; 이슬's menus choose the row under the pointer, so without this a menu opened from the
/// keyboard would choose wherever the pointer happened to rest, and Enter would run that.
internal sealed class PointerGate
{
    private Win32.POINT at;

    /// The menu opens: the pointer's place now is where it rests.
    public void Reset() => Win32.GetCursorPos(out at);

    /// It has left that place.
    public bool Moved
    {
        get
        {
            Win32.GetCursorPos(out var now);
            return now.X != at.X || now.Y != at.Y;
        }
    }
}
