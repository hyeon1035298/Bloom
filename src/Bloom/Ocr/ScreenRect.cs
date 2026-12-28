namespace Bloom.Ocr;

/// A rectangle of the screen in physical pixels (virtual-screen coordinates).
internal readonly record struct ScreenRect(int X, int Y, int Width, int Height)
{
    /// The least width and height an area can have.
    public const int Least = 4;

    public bool IsEmpty => Width < Least || Height < Least;

    /// One past the last pixel on each side.
    public int Right => X + Width;

    public int Bottom => Y + Height;

    public bool Has(int x, int y) => x >= X && x < Right && y >= Y && y < Bottom;
}
