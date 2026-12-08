namespace Bloom.Ocr.GoogleLens;

/// Where Lens found a line: its centre and size in shares of the picture's width and height, and its clockwise turn in
/// radians (Chromium's CenterRotatedBox, normalized).
internal readonly record struct LensBox(double CenterX, double CenterY, double Width, double Height, double Rotation);
