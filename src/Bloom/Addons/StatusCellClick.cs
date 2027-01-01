using System.Runtime.InteropServices;
using Bloom.Native;

namespace Bloom.Addons;

/// A click on the taskbar's network, sound and battery cell as PillTaskbar sends it (StatusCell): the cell in pixels of the
/// screen, the tick (GetTickCount) of the press, and the one after which Windows' own panel opens in the place of Bloom's
/// window.
[StructLayout(LayoutKind.Sequential)]
internal struct StatusCellClick
{
    /// A press takes the front from the window a moment before the taskbar hears of it.
    private const uint JustBefore = 300;

    public Win32.RECT Cell;
    public uint Pressed, Until;

    public readonly bool IsLate(uint now) => unchecked((int)(now - Until)) >= 0;

    /// Whether it closes the window: one that still shows, or that went by itself as this press took the front from it.
    /// `leftAt`: the tick it lost the front at the last time; null: it did not go that way.
    public readonly bool Closes(bool shows, uint? leftAt) => shows || leftAt is { } left && unchecked((int)(left - (Pressed - JustBefore))) >= 0;
}
