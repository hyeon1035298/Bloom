using System;
using Bloom.App;

namespace Bloom.Ui;

/// What the pieces of the system window work with. `Close` closes the window, `Run` runs one of Bloom's own commands, `Save`
/// writes what Bloom keeps before the PC sleeps.
internal sealed record SystemContext(SystemPages Pages, PcState Pc, PopupMenu Menu, Action Close, Action<string> Run, Action Save)
{
    /// Windows' settings in the place of the window. `page`: a WindowsPage.
    public void OpenWindows(string page)
    {
        Close();
        Pc.OpenSettings(page);
    }
}
