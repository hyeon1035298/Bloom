using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Input;

namespace Bloom.Ui;

/// A card of the chat window's page that can be pressed: a flat plane in a thin line, a step up under the pointer
/// and another while it is the chosen one, which its plane alone tells. A button to the keyboard and to a screen reader,
/// by `name`.
internal class PageCard : SmoothBorder
{
    private readonly bool chosen;
    private readonly Action open;

    protected PageCard(string name, bool chosen, Action open)
    {
        this.chosen = chosen;
        this.open = open;
        BorderBrush = Theme.P.CardLine;
        BorderThickness = new Thickness(1);
        Role = () => Radii.Block;
        Look = _ => Paint();
        Cursor = Cursors.Hand;
        MouseEnter += (_, _) => Paint();
        MouseLeave += (_, _) => Paint();
        MouseLeftButtonUp += (_, e) =>
        {
            open();
            e.Handled = true;
        };
        AutomationProperties.SetName(this, name);
        if (chosen) AutomationProperties.SetItemStatus(this, Tr("선택됨", "Selected"));
        TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2));
        TutorialParts.Keys(this, open, enter: true);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new InvokeBorder.Peer(this, open);

    private void Paint()
    {
        Background = chosen ? Theme.P.PaneOn : IsMouseOver ? Theme.P.PaneOver : Theme.P.Pane;
    }
}
