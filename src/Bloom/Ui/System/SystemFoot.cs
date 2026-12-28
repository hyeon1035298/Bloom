using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The foot of a page. The first one has the way to its order and what belongs to the whole PC, the others Windows' own
/// page and a new look for what they list.
internal sealed class SystemFoot : DockPanel
{
    private const double GlyphSize = 15, KeyGap = 2, WordsSize = 13;

    /// From the last region to what is pressed, and from there to the window's lower edge.
    private const double Ends = 7;

    private readonly SystemContext context;
    private readonly InvokeBorder? again;

    public SystemFoot(SystemContext context, SystemMenus menus)
    {
        this.context = context;
        Height = SystemLines.Foot;
        double side = SystemLines.Side - SystemLines.FootIn;
        Margin = new Thickness(side, Ends - SystemLines.Gap, side, Ends); // the last region keeps its own gap
        LastChildFill = false;
        switch (context.Pages.Page)
        {
            case SystemPage.Parts:
                var pen = SystemPieces.Key(G.Pen, GlyphSize, Tr("편집", "Edit"), () => context.Pages.Go(SystemPage.Edit));
                AutomationProperties.SetAutomationId(pen, SystemPages.Pen);
                InvokeBorder power = null!, leave = null!;
                var ending = PcEnding.All(context.Pc)[0]; // the lock
                leave = SystemPieces.Key(ending.Glyph, GlyphSize, ending.Name, () => menus.Leave(ending, leave));
                var settings = SystemPieces.Key(G.Settings, GlyphSize, Tr("Windows 설정", "Windows Settings"), () => context.OpenWindows(WindowsPage.Home));
                power = SystemPieces.Key(G.Power, GlyphSize, PcPart.Power.Name, () => menus.Power(power));
                Children.Add(pen);
                foreach (var key in (InvokeBorder[])[power, settings, leave]) AtEnd(key);
                break;
            case SystemPage.Edit:
                var told = Theme.T(Tr("바꾸면 바로 저장됩니다", "Changes are saved right away"), WordsSize, Theme.P.TextOnFrame);
                told.Margin = new Thickness(SystemLines.FootIn, 0, SystemLines.FootIn, 0);
                Children.Add(told);
                break;
            case SystemPage.Wifi:
                Children.Add(Link(Tr("네트워크 설정", "Network settings"), WindowsPage.Wifi));
                AtEnd(again = Again());
                break;
            case SystemPage.Bluetooth:
                Children.Add(Link(Tr("블루투스 설정", "Bluetooth settings"), WindowsPage.Bluetooth));
                AtEnd(again = Again());
                break;
            default:
                Children.Add(Link(Tr("소리 설정", "Sound settings"), WindowsPage.Sound));
                break;
        }
        Read();
    }

    private void AtEnd(InvokeBorder key)
    {
        key.Margin = new Thickness(KeyGap, 0, 0, 0);
        SetDock(key, Dock.Right);
        Children.Add(key);
    }

    private InvokeBorder Again() => SystemPieces.Key(G.Refresh, GlyphSize, Tr("새로고침", "Refresh"), context.Pages.Refresh);

    /// Words that lead to a page of Windows' settings.
    private InvokeBorder Link(string label, string page)
    {
        var words = Theme.T(label, WordsSize, Theme.P.TextDim);
        var link = new InvokeBorder(() => context.OpenWindows(page))
        {
            Child = words,
            Role = () => Radii.Control(SystemLines.Foot),
            Padding = new Thickness(SystemLines.FootIn, 0, SystemLines.FootIn, 0),
            Background = System.Windows.Media.Brushes.Transparent,
        };
        AutomationProperties.SetName(link, label);
        link.MouseEnter += (_, _) => words.Foreground = Theme.P.Text;
        link.MouseLeave += (_, _) => words.Foreground = Theme.P.TextDim;
        link.TakePointer();
        link.TakeKeyboard();
        return link;
    }

    public void Read() => again?.IsEnabled = context.Pages.Stands == RadioStands.On;
}
