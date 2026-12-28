using Bloom.Native;

namespace Bloom.Ui;

/// A row dragged out of the launcher (RowDragOut). The launcher lies over the window it is meant for, so it goes out of the
/// way as the pointer leaves it: cloaked, not hidden, as it comes back just as it was when nothing takes the row (Esc, a
/// place that takes no files). A pinned one stays where it is.
internal sealed partial class Launcher
{
    private bool aside;

    private void WireDragOut() => PreviewDragLeave += (_, _) =>
    {
        if (RowDragOut.Active && !Pinned && PointerOutside()) StepAside();
    };

    /// From one part of the launcher to the next is a leave too.
    private bool PointerOutside() => Win32.GetCursorPos(out var at) && Win32.GetWindowRect(Handle, out var box)
        && (at.X < box.Left || at.X >= box.Right || at.Y < box.Top || at.Y >= box.Bottom);

    private void StepAside()
    {
        if (aside) return;
        aside = true;
        Glass.Cloak(Handle, true);
    }

    /// Taken by another program, the launcher is done, as after a run.
    private void DragEnded(bool taken)
    {
        swallowUp = true; // the button may still be down (Esc, a file that is gone): its release clicks nothing
        if (taken && !Pinned) Dismiss();
        if (!aside) return;
        aside = false;
        Glass.Cloak(Handle, false);
    }
}
