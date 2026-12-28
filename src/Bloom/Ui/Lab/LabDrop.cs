using System;
using System.Collections.Generic;
using System.Windows;

namespace Bloom.Ui;

/// A place on a lab screen that files are dropped on (a picture's, a video's, a font's): it shows the copy cursor for
/// files it can take, lights while they are over it, and hands them over on the drop. Files it does not take go on to
/// the window, which offers them to the screen (LabView.Accept) as a drop anywhere else would.
internal static class LabDrop
{
    /// `fits`: some of the files are of a kind the place takes; `take`: the place takes them (true when taken);
    /// `lit`: the place lights (true) or goes back (false).
    public static void Wire(UIElement place, Func<IReadOnlyList<string>, bool> fits, Func<IReadOnlyList<string>, bool> take, Action<bool>? lit = null)
    {
        place.AllowDrop = true;
        void Over(DragEventArgs e)
        {
            bool ok = IncomingDrop.Files(e) is { } files && fits(files);
            lit?.Invoke(ok);
            if (!ok) return; // the window's own cursor for them
            e.Effects = IncomingDrop.Effect(e.AllowedEffects);
            e.Handled = true;
        }
        place.DragEnter += (_, e) => Over(e);
        place.DragOver += (_, e) => Over(e);
        place.DragLeave += (_, _) => lit?.Invoke(false);
        place.Drop += (_, e) =>
        {
            lit?.Invoke(false);
            if (IncomingDrop.Files(e) is not { } files || !fits(files) || !take(files)) return;
            e.Effects = IncomingDrop.Effect(e.AllowedEffects);
            e.Handled = true;
        };
    }
}
