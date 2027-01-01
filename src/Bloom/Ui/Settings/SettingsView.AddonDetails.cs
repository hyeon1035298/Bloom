using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Addons;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

internal sealed partial class SettingsView
{
    private readonly MotionTrack detailMotion = new();
    private AddonDisclosure? detail;
    private bool detailOpen, detailEnabled;
    private double detailShown;

    private void LeaveDirectory()
    {
        (Window.GetWindow(this) as SettingsWindow)?.CloseQuickAddon();
        detailMotion.Stop();
        detail = null;
        if (!OnAddonPages)
        {
            addonScope = "all";
            addonQuery = "";
        }
    }

    /// A redraw can replace the controls during a transition. The track belongs to the view and paints the
    /// current disclosure, not the old visual tree. Reversing starts from the fraction actually visible.
    private void RevealDetail(bool open)
    {
        detailOpen = open;
        double from = detailShown, to = open ? 1 : 0;
        double duration = Motion.Moves ? Motion.EnterMs * Math.Abs(to - from) : 0;
        detailMotion.Play(this, duration, t =>
        {
            detailShown = from + (to - from) * Motion.Out(t);
            detail?.Show(detailShown);
        });
    }

    private void AddonDetail(Row row, AddonView view, bool enabled)
    {
        var art = AddonArt.For(view.Addon.Id);
        string about = view.About.Words ?? "";
        if (art is null && about.Length == 0) return;
        var body = new DockPanel { Margin = new Thickness(18, 16, 18, 16) };
        if (art is not null)
        {
            var sample = new SmoothBorder
            {
                Child = art,
                Background = Theme.P.Raised,
                CornerRadius = Radii.Raised,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(12, 0, 0, 0),
            };
            DockPanel.SetDock(sample, Dock.Right);
            body.Children.Add(sample);
        }
        if (about.Length > 0)
        {
            var words = Theme.T(Hangul.KeepAll(about), 13, Theme.P.TextDim, ellipsis: false);
            words.LineHeight = 20;
            words.TextWrapping = TextWrapping.Wrap;
            body.Children.Add(words);
        }
        var arrow = new Border { Child = Theme.Glyph(G.Right, 12, Theme.P.TextDim) };
        void ToggleDetail()
        {
            RevealDetail(!detailOpen);
            if (arrow.Parent is InvokeBorder button) InvokeBorder.Toggled(button, detailOpen);
        }
        var key = new InvokeBorder(ToggleDetail)
        {
            Width = 28,
            Height = 28,
            Margin = new Thickness(8, 0, 0, 0),
            CornerRadius = Radii.Row,
            Child = arrow,
            VerticalAlignment = VerticalAlignment.Center,
            IsOn = () => detailOpen,
            Tag = (Func<Key, bool>)(key =>
            {
                if (key is not (Key.Left or Key.Right) || Keyboard.Modifiers != ModifierKeys.None) return false;
                if (detailOpen != (key == Key.Right)) ToggleDetail();
                return true;
            }),
            ToolTip = Tr("자세히", "Details"),
        };
        AutomationProperties.SetName(key, view.Name + ", " + key.ToolTip);
        key.TakePointer(plane: true);
        key.TakeKeyboard();
        row.Add(key, GridLength.Auto);

        bool first = detail is null;
        detail = new AddonDisclosure(arrow, new Border
        {
            BorderBrush = Theme.P.Rule,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Child = body,
        });
        Card().Children.Add(detail);
        if (first)
        {
            detailOpen = enabled;
            detailShown = enabled ? 1 : 0;
        }
        detail.Show(detailShown);
        if (!first && enabled != detailEnabled) RevealDetail(enabled);
        detailEnabled = enabled;
    }
}
