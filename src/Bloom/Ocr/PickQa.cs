using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Ocr;

/// QA (--qa-pick): what a run moves in the colour picker in place of the mouse and the keys (ColorPick.RunForQa): the
/// tip, the colours collected, the magnifier's zoom step and sample size; and the overlays it reads back.
internal sealed class PickQa(PickSession session, IReadOnlyList<Window> overlays, Func<int, int, Color> at, Action changed, Action<int, int> view)
{
    public PickSession Session => session;

    public IReadOnlyList<Window> Overlays => overlays;

    /// The pointer at (x, y), as a mouse move.
    public void Move(int x, int y)
    {
        session.MoveTo(x, y);
        changed();
    }

    /// An arrow key (with Shift: 10).
    public void Nudge(int dx, int dy)
    {
        session.Nudge(dx, dy);
        changed();
    }

    /// Shift+click: the colour under the tip collected.
    public void Collect()
    {
        session.Collect(at(session.X, session.Y));
        changed();
    }

    /// The zoom step (0 widest) and the sample size (1, 3 or 5), as the wheel and the keys 1, 3, 5 set them.
    public void View(int step, int sample) => view(step, sample);
}
