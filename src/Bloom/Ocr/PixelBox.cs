namespace Bloom.Ocr;

/// An upright rectangle of a picture in whole pixels: from (X0, Y0) up to but not including (X1, Y1).
internal readonly record struct PixelBox(int X0, int Y0, int X1, int Y1)
{
    public int Width => X1 - X0;
    public int Height => Y1 - Y0;
}
