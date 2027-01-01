using System.Windows;

namespace Bloom.Ui;

/// A place on an artboard (in its own units) a click on the canvas chooses by its key: a layer, a letter, a piece.
internal sealed record StudioSpot(string Key, Rect Area);
