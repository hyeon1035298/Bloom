using Bloom.Addons;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

/// The system window (Ui\System): it opens from the taskbar's network, sound and battery cell and from the PC's parts on
/// the home (Engine.SystemParts.cs).
internal sealed partial class Host
{
    private SystemWindow? system;
    private uint? systemLeft; // the tick at which the last one lost the front, where it closed by that

    /// `near`: what it is opened from, in pixels of the screen.
    public void OpenSystem(SystemPage page = SystemPage.Parts, Win32.RECT? near = null)
    {
        EcoMode.Off();
        Window.Dismiss();
        if (system is null)
        {
            var made = system = new SystemWindow(PcState.Now, page, RunCommand, SaveAll);
            made.Closed += (_, _) => (system, systemLeft) = (null, made.LeftAt);
            made.Open(near);
        }
        else system.Go(page, near);
        Front(system);
    }

    /// A press on the taskbar's cell opens the window there, and closes it where it shows.
    private void PressStatusCell(StatusCellClick click)
    {
        if (click.Closes(system is not null, systemLeft)) system?.Shut();
        else OpenSystem(near: click.Cell);
    }
}
