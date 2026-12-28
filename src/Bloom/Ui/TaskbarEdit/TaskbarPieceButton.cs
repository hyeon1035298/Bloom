using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;

namespace Bloom.Ui;

/// What a tile and a chip of 작업표시줄 꾸미기 share: a button that puts something on the taskbar or takes it off. On, it lies
/// on a chosen thing's plane with its name semibold; off, on a faint tile. It stays the same element while what it
/// stands for comes and goes, so the keyboard and the pointer stay on it.
internal abstract class TaskbarPieceButton : SmoothBorder
{
    private readonly Action press;
    private bool on, hover;

    protected TaskbarPieceButton(string label, double size, Action press)
    {
        this.press = press;
        Cursor = Cursors.Hand;
        Words = Theme.Label(label, size, Theme.P.TextDim, inBorder: true);
        Words.HorizontalAlignment = HorizontalAlignment.Center;
        Words.TextAlignment = TextAlignment.Center;
        AutomationProperties.SetName(this, label);
    }

    /// Its name, which the button that inherits this puts in its place.
    protected TextBlock Words { get; }

    /// On the taskbar now.
    public bool On
    {
        get => on;
        set
        {
            bool changed = value != on;
            on = value;
            AutomationProperties.SetItemStatus(this, on ? Tr("켜짐", "On") : Tr("꺼짐", "Off"));
            Paint();
            if (changed) InvokeBorder.Toggled(this, value);
        }
    }

    /// Makes it a Tab stop, once its corner is set (which the ring follows), and paints it.
    protected void Ready()
    {
        TutorialParts.TabStop(this, Radii.Grown(CornerRadius, 2));
        TutorialParts.Keys(this, press, enter: true);
        ButtonPress.On(this, over =>
        {
            hover = over;
            Paint();
        }).Click = press;
        Paint();
    }

    protected virtual void Paint()
    {
        Background = ButtonLook.Tile(on, hover);
        Words.Foreground = on || hover ? Theme.P.Text : Theme.P.TextDim;
        Words.FontWeight = on ? Theme.Semi : Theme.Regular;
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new InvokeBorder.Peer(this, press, () => On);
}
