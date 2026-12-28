using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// A device the sound can come out of: checked while it is the one in use, and changed to by a press.
internal sealed class SystemOutput : Decorator
{
    private const double CheckSize = 14;

    private readonly GlyphName name = new();
    private readonly TextBlock check = Theme.Glyph(G.Check, CheckSize, Theme.P.Text);
    private SystemControl.AudioDevice device;

    public SystemOutput(SystemControl.AudioDevice device, SystemMenus menus)
    {
        this.device = device;
        check.Margin = new Thickness(SystemLines.EndGap, 0, 0, 0);
        Child = new SystemRow(SystemLines.LowRow, name, () => menus.Choose(this.device), check);
    }

    public void Show(SystemControl.AudioDevice now)
    {
        device = now;
        name.Show(PcGlyphs.Of(now), now.Name, lit: now.Default);
        check.Visibility = now.Default ? Visibility.Visible : Visibility.Collapsed;
        AutomationProperties.SetName(Child, now.Default ? $"{now.Name}, {Tr("선택됨", "Selected")}" : now.Name);
    }
}
