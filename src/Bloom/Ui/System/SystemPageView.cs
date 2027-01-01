using System.Windows;
using System.Windows.Controls;
using Bloom.App;

namespace Bloom.Ui;

/// A page of the system window between its head and its foot. It is made anew each time it is gone to, and follows the PC
/// from then on: a constructor ends with Read, and the window reads again at each change (SystemPages.Changed).
internal abstract class SystemPageView(SystemContext context, SystemMenus menus) : StackPanel
{
    protected SystemContext Context { get; } = context;
    protected SystemMenus Menus { get; } = menus;
    protected SystemPages Pages => Context.Pages;
    protected PcState Pc => Context.Pc;

    /// The page that is gone to.
    public static SystemPageView Of(SystemContext context, SystemMenus menus) => context.Pages.Page switch
    {
        SystemPage.Wifi => new SystemWifiView(context, menus),
        SystemPage.Bluetooth => new SystemBluetoothView(context, menus),
        SystemPage.Sound => new SystemSoundView(context, menus),
        SystemPage.Edit => new SystemEditView(context, menus),
        _ => new SystemPartsView(context, menus),
    };

    /// Shows the PC as it stands now.
    public abstract void Read();

    protected static void Show(UIElement piece, bool there) => piece.Visibility = there ? Visibility.Visible : Visibility.Collapsed;
}
