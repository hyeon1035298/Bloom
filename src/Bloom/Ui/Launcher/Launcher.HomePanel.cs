using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// 홈 편집's panel (Ui\Home\HomePanel.cs): everything that is set while the home is edited stands beside the launcher, and the
/// home keeps the look it has. Its first two pages are made of the choices (Launcher.HomeChoices.cs), the third is the
/// drawer (Launcher.HomeDrawer.cs). Where the screen has no room for it beside the launcher the tools lie on the home
/// itself instead (EditsInside).
internal sealed partial class Launcher
{
    private HomePanel? panel;
    private (PanelTab Tab, string? Key, HomeSheet? Sheet, string Language)? filled; // what the panel's page was made of
    private (int From, int To)? pushed; // the launcher's left edge before and after it made room for the panel

    /// The tools are on the home, not on a panel beside it.
    private bool EditsInside => EditsHome && panel is null;

    /// The panel comes as the editing begins, if there is room for it.
    private void OpenPanel()
    {
        if (panel is not null || !IsShowing || (Unattended.On || Capturing) && !PanelForQa || !MakeRoom()) return;
        var tab = Home.Order().Any(w => w.On) ? PanelTab.Whole : PanelTab.Add;
        host.Tools.Panel = panel = new HomePanel(host.Tools, tab, UndoHome, RedoHome, ToggleHomeEdit, TurnPanel);
        panel.PreviewKeyDown += PanelKey;
        panel.PreviewMouseDown += (_, _) => actions.Close(); // what it chooses next is of the home as it is then
        panel.PreviewMouseLeftButtonUp += (_, _) => Dispatcher.BeginInvoke(ShowPanel);
        ChromeAnew();
    }

    private void ClosePanel()
    {
        if (panel is not { } p) return;
        bool keyed = p.IsActive;
        if (drawer is not null) DropDrawer();
        (host.Tools.Panel, panel, filled) = (null, null, null);
        ChromeAnew();
        if (keyed && IsShowing) Unattended.Activate(this);
        p.Leave();
        if (pushed is { } was && Win32.GetWindowRect(Handle, out var r) && r.Left == was.To) MoveTo(was.From, r.Top);
        pushed = null;
        host.Tools.Layout();
    }

    /// The search line's end and the footer hold other things with the panel than without it.
    private void ChromeAnew() => (hintKey, footKey) = (null, null);

    private void MoveTo(int x, int y) =>
        Win32.SetWindowPos(Handle, IntPtr.Zero, x, y, 0, 0, Win32.SWP_NOSIZE | Win32.SWP_NOZORDER | Win32.SWP_NOACTIVATE);

    /// The launcher moved aside where the panel has no room on either side of it. False: there is none for the two.
    private bool MakeRoom()
    {
        if (Unattended.On) return true; // off every screen
        if (ScreenOf(OwnMonitor()) is not var (work, scale) || !Win32.GetWindowRect(Handle, out var r)) return false;
        if (HomePanel.Place(r, work, scale) is not { } place) return false;
        if (place.Launcher is not { } to) return true;
        pushed = (r.Left, to);
        MoveTo(to, r.Top);
        return true;
    }

    /// The launcher was put in its place anew (another monitor, another scale) with the panel out.
    private void KeepRoom()
    {
        if (panel is null) return;
        pushed = null;
        if (MakeRoom()) return;
        ClosePanel();
        Dispatcher.BeginInvoke(() => Refresh(true));
    }

    /// With every change of the view and of what is chosen: the panel is out while the edited home shows, with what there
    /// is to choose now.
    private void ShowPanel()
    {
        if (panel is not { } p) return;
        bool away = !EditsHome;
        if (away && p.IsActive) Unattended.Activate(this); // what took the home's place wants the keyboard
        if (p.Away != away || !away && !p.IsVisible)
        {
            p.Away = away;
            host.Tools.Layout();
        }
        if (away) return;
        p.Steps(HomeHistory.Any, HomeHistory.CanRedo);
        FillPanel(p);
    }

    private void FillPanel(HomePanel p)
    {
        if (p.Tab == PanelTab.Add || tried is not null || p.Pressed) return; // pressed: once it is let go (OpenPanel)
        var block = p.Tab == PanelTab.Block ? ChosenBlock : null;
        var now = (p.Tab, block?.Key, homeGrid.Sheet, Lang.Code);
        if (filled == now) return;
        var was = filled;
        filled = now;
        bool stay = was is { } before && before.Tab == now.Tab && before.Key == now.Key;
        int keyed = p.Choices is { IsKeyboardFocusWithin: true } had ? had.Index : -1;
        var menu = new HomeChoices(cards: true);
        if (p.Tab == PanelTab.Whole) HomeWide(menu);
        else if (block is null) menu.Note(Tr("홈에서 블록을 누르면 여기에서 바꿀 수 있습니다", "Click a block on Home to change it here"));
        else BlockChoices(menu, block, (change, _) => change());
        p.Fill(menu, stay);
        if (keyed >= 0) menu.First(keyed);
    }

    /// Page `tab` of the panel in front.
    private void TurnPanel(PanelTab tab)
    {
        if (panel is not { } p || p.Tab == tab) return;
        p.Turn(tab);
        if (tab == PanelTab.Add) FillDrawer();
        ShowDrawer();
        ShowPanel();
    }

    /// What there is to choose for block `key`, the keyboard in it at choice `focus` (null: it stays where it is).
    private void ShowBlockPage(string key, int? focus)
    {
        if (ChosenBlock is null || BlockOf(key) != ChosenBlock) ChooseBlock(key);
        TurnPanel(PanelTab.Block);
        if (focus is { } at) panel!.TakeKeys(at);
    }

    /// A key while the keyboard is in the panel: Esc goes back to the home, Tab and Enter do what they do in any window.
    private void PanelKey(object sender, KeyEventArgs e)
    {
        if (panel is not { } p) return;
        var (key, mods) = (e.Key == Key.System ? e.SystemKey : e.Key, Keyboard.Modifiers);
        bool ctrl = mods == ModifierKeys.Control;
        if (Busy && !(ctrl && key == Key.E)) // what is in the hand goes back first
        {
            if (key == Key.Escape) EditEscape();
        }
        else if (key == Key.Escape)
            BackToHome();
        else if (ctrl && key == Key.E) ToggleHomeEdit();
        else if (ctrl && key == Key.Z) UndoHome();
        else if (ctrl && key == Key.Y || key == Key.Z && mods == (ModifierKeys.Control | ModifierKeys.Shift)) RedoHome();
        else if (mods != ModifierKeys.None || !(p.Tab == PanelTab.Add && WalkDrawer(p, key) || p.Walk(key))) return;
        e.Handled = true;
    }

    /// The keyboard from the panel's tabs into the drawer, and along it.
    private bool WalkDrawer(HomePanel p, Key key)
    {
        if (drawer is not { } d) return false;
        if (d.IsKeyboardFocusWithin) return d.Walk(key);
        if (key != Key.Down || !p.Walk(key)) return false; // on none of the tabs
        d.TakeFocus();
        return true;
    }

    private void BackToHome()
    {
        Unattended.Activate(this);
        FocusBox();
    }

    // ── QA and tests ────────────────────────────────────────────────────────────────────────────

    /// The panel comes in a run with no one in front of it too.
    internal static bool PanelForQa { get; set; }

    internal HomePanel? HomePanelForQa => panel;

    internal void TurnPanelForQa(PanelTab tab) => TurnPanel(tab);
}
