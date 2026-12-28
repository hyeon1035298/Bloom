using System;
using System.Windows;
using System.Windows.Input;

namespace Bloom.Ui;

/// A tool that draws the whole of its window, the ground and the line along the top too, instead of the body under the
/// window's own head (GlassFrame).
internal interface IWholeTool : ITool
{
    /// What it is drawn with, which the window's own buttons are as well.
    Palette Look { get; }

    /// The window's own buttons (attach, on top, close), for the end of its top line.
    FrameworkElement WindowButtons { set; }

    /// The size its window opens at, and that below which it has no place for its keys, in dip at 100 %.
    Size Opens { get; }
    Size Least { get; }

    /// How high it is at most in a column beside the launcher, whose height the tools there share; null: as high as they are.
    double? High { get; }

    /// Asks for a window so much higher (below 0: lower; 0: only High is another), and says how much that came to: nothing in
    /// such a column, less where the screen ends. The window sets it.
    Func<double, double>? Grow { set; }

    /// A key it takes before the window does.
    bool TakesKey(Key key);
}
