using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// The pages of 홈 편집's panel: the block pressed on the home, all of them, and the blocks to put in.
internal enum PanelTab
{
    Block,
    Whole,
    Add,
}

/// 홈 편집's own window beside the launcher, so that the home is seen as it is while it is changed: 되돌리기, 다시 실행 and 완료
/// over three pages, which the launcher fills (Launcher.HomePanel.cs). It is one of the launcher's group and placed with it
/// (ToolDock). The pointer works in it without the keyboard leaving the launcher; Tab past the last block goes in.
internal sealed class HomePanel : Window
{
    private const double Across = 372, Beside = 12;
    private const double HeadHigh = 60, Side = 14, UnderTabs = 12, Round = 34;

    private readonly ToolDock dock;
    private readonly Action undo, redo, done;
    private readonly Action<PanelTab> turn;
    private readonly SmoothBorder frame = new() { LayoutTransform = Theme.Zoom };
    private InvokeBorder undoButton = null!, redoButton = null!;
    private Segmented tabs = null!;
    private ScrollViewer scroll = null!;
    private bool leaving;

    public HomePanel(ToolDock dock, PanelTab tab, Action undo, Action redo, Action done, Action<PanelTab> turn)
    {
        (this.dock, Tab, this.undo, this.redo, this.done, this.turn) = (dock, tab, undo, redo, done, turn);
        Title = "Bloom " + Tr("홈 편집", "Edit Home");
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        (Left, Top, Width, Height) = (-32000, -32000, Across, 600);
        GlassFrame.Prepare(this, moves: false);
        Content = frame;
        Dress();
        Activated += (_, _) => dock.Entered();
        Deactivated += (_, _) => dock.Left();
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this);
            GlassFrame.Paint(this, frame);
            HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
            Glass.CloakFirstFrame(this);
        };
    }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// The page shown.
    public PanelTab Tab { get; private set; }

    /// The home is not on the launcher's screen (a form is): the panel waits out of sight.
    public bool Away { get; set; }

    /// What the pages lie in; the drawer is put here by the launcher.
    public Grid Pages { get; private set; } = null!;

    /// Over everything: the picture the pointer takes along.
    public Canvas Aloft { get; private set; } = null!;

    /// What there is to choose on the page shown; null on that of the blocks to put in.
    public HomeChoices? Choices => scroll.IsVisible || Tab != PanelTab.Add ? scroll.Content as HomeChoices : null;

    /// QA: what a picture of the group draws of it.
    public FrameworkElement FrameForQa => frame;

    /// The pointer is down on something in it.
    public bool Pressed => Mouse.LeftButton == MouseButtonState.Pressed && (IsMouseOver || IsMouseCaptureWithin);

    /// Everything in it made in the colours of now; the pages come from the launcher.
    public void Dress()
    {
        undoButton = HeadButton(G.Undo, Tr("되돌리기", "Undo"), "Ctrl+Z", undo);
        redoButton = HeadButton(G.Redo, Tr("다시 실행", "Redo"), "Ctrl+Y", redo);
        var finish = (InvokeBorder)ActionButton.Make(Tr("완료", "Done"), true, done);
        finish.ToolTip = Tr("편집 완료 (Esc, Ctrl+E)", "Finish editing (Esc, Ctrl+E)");
        finish.TakeKeyboard();
        var name = Theme.T(Tr("홈 편집", "Edit Home"), TextSize.Row, Theme.P.Text, Theme.Semi);
        name.VerticalAlignment = VerticalAlignment.Center;
        var head = new DockPanel { Height = HeadHigh, Margin = new Thickness(Side + 10, 0, Side + 4, 0), LastChildFill = true };
        foreach (var part in new FrameworkElement[] { finish, redoButton, undoButton })
        {
            DockPanel.SetDock(part, Dock.Right);
            part.VerticalAlignment = VerticalAlignment.Center;
            head.Children.Add(part);
        }
        head.Children.Add(name);

        tabs = new Segmented([(nameof(PanelTab.Block), Tr("이 블록", "This block")), (nameof(PanelTab.Whole), Tr("홈 전체", "Whole Home")), (nameof(PanelTab.Add), Tr("블록 추가", "Add blocks"))],
            Tab.ToString(), form: SegmentedForm.Line)
        { Margin = new Thickness(Side, 0, Side, UnderTabs) };
        tabs.Fill();
        tabs.TakeKeyboard();
        tabs.Picked += tab => turn(Enum.Parse<PanelTab>(tab));
        DockPanel.SetDock(head, Dock.Top);
        DockPanel.SetDock(tabs, Dock.Top);

        // the thumb goes in the right inset, and the cards are as wide with it as without
        scroll = PickerSpace.Scroller(new Border());
        scroll.Margin = new Thickness(Side, 0, 0, 0);
        scroll.PanningMode = PanningMode.VerticalOnly;
        Pages = new Grid { Children = { scroll } };
        Aloft = new Canvas { IsHitTestVisible = false };
        frame.Child = new Grid { Children = { new DockPanel { Children = { head, tabs, Pages } }, Aloft } };
        Turn(Tab);
        if (IsLoaded) GlassFrame.Paint(this, frame);
    }

    private static InvokeBorder HeadButton(char glyph, string label, string keys, Action act)
    {
        var button = new InvokeBorder(act)
        {
            Width = Round,
            Height = Round,
            CornerRadius = Radii.Control(Round),
            Child = Theme.Glyph(glyph, 15, Theme.P.TextDim),
            ToolTip = $"{label} ({keys})",
            Margin = new Thickness(0, 0, 4, 0),
        };
        AutomationProperties.SetName(button, label);
        AutomationProperties.SetAcceleratorKey(button, keys);
        button.TakePointer(plane: true);
        button.TakeKeyboard();
        return button;
    }

    /// Whether there is a change to take back, and one to put back.
    public void Steps(bool back, bool again)
    {
        foreach (var (button, can) in new[] { (undoButton, back), (redoButton, again) })
        {
            if (button.IsEnabled == can) continue;
            if (!can && button.IsKeyboardFocused) tabs.FocusChosen();
            (button.IsEnabled, button.Opacity) = (can, can ? 1 : ButtonLook.Unusable);
        }
    }

    /// Page `tab` in front, as it was left.
    public void Turn(PanelTab tab)
    {
        Tab = tab;
        tabs.Set(tab.ToString());
        scroll.Visibility = tab == PanelTab.Add ? Visibility.Collapsed : Visibility.Visible;
    }

    /// `choices` on the page shown; `stay`: they are of the same thing as those before, and as far down as they were.
    public void Fill(HomeChoices choices, bool stay)
    {
        choices.Margin = new Thickness(0, 0, Side, Side);
        double at = stay ? scroll.VerticalOffset : 0;
        scroll.Content = choices;
        UpdateLayout();
        scroll.ScrollToVerticalOffset(at);
    }

    // ── its place ───────────────────────────────────────────────────────────────────────────────

    /// Where the panel goes beside a launcher at `launcher` on the work area `work`, `scale` pixels to a dip: its left
    /// edge, on the right while there is room, else on the left, else on the right of the launcher moved to `Launcher`.
    /// Null: the two do not go beside each other here.
    internal static (int X, int Width, int? Launcher)? Place(Win32.RECT launcher, Win32.RECT work, double scale)
    {
        int width = (int)Math.Round(Across * scale), gap = (int)Math.Round(Beside * scale);
        if (launcher.Right + gap + width <= work.Right) return (launcher.Right + gap, width, null);
        if (launcher.Left - gap - width >= work.Left) return (launcher.Left - gap - width, width, null);
        int to = work.Right - width - gap - (launcher.Right - launcher.Left);
        return to >= work.Left ? (work.Right - width, width, to) : null;
    }

    /// Beside the launcher at `launcher`, as high as it. Dragged where there is no room, it stays on the screen, over it.
    public void Follow(Win32.RECT launcher, Win32.RECT work, double scale)
    {
        int width = (int)Math.Round(Across * scale), x = Unattended.On ? launcher.Right + (int)Math.Round(Beside * scale)
            : Place(launcher, work, scale) is { Launcher: null } at ? at.X : work.Right - width;
        Win32.SetWindowPos(new WindowInteropHelper(this).EnsureHandle(), Topmost ? Win32.HWND_TOPMOST : Win32.HWND_NOTOPMOST, x, launcher.Top, width, launcher.Bottom - launcher.Top, Win32.SWP_NOACTIVATE);
    }

    // ── the keyboard ────────────────────────────────────────────────────────────────────────────

    /// The keyboard comes in: to the choices, or the tabs where there are none.
    public void TakeKeys(int at = 0)
    {
        Unattended.Activate(this);
        UpdateLayout();
        if (Choices is { } choices) choices.First(at);
        if (Choices?.IsKeyboardFocusWithin != true) tabs.FocusChosen();
    }

    /// An arrow in it, from the tabs into the page and along what is on it. The drawer walks by itself (HomeDrawer.Walk).
    public bool Walk(Key key)
    {
        if (key is not (Key.Left or Key.Right or Key.Up or Key.Down)) return false;
        int by = key is Key.Left or Key.Up ? -1 : 1;
        if (tabs.IsKeyboardFocusWithin)
        {
            if (key is Key.Left or Key.Right) tabs.PickBeside(by);
            else if (key == Key.Down) Choices?.First();
            return true;
        }
        if (Choices is not { IsKeyboardFocusWithin: true } choices) return false;
        if (key == Key.Up && choices.Index == 0) tabs.FocusChosen();
        else if (key is Key.Up or Key.Down || !choices.Nudge(by)) choices.Step(by);
        return true;
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_MOUSEACTIVATE = 0x0021, MA_NOACTIVATE = 3;
        if (msg == WM_MOUSEACTIVATE)
        {
            handled = true;
            Dispatcher.BeginInvoke(dock.Pressed, DispatcherPriority.Input);
            return new IntPtr(MA_NOACTIVATE);
        }
        if (dock.KeepLook(hwnd, msg, wParam) is not { } kept) return IntPtr.Zero;
        handled = true;
        return kept;
    }

    /// Closed by the launcher: the editing is over.
    public void Leave()
    {
        leaving = true;
        Close();
    }

    /// Alt+F4 on it is 완료.
    protected override void OnClosing(CancelEventArgs e)
    {
        base.OnClosing(e);
        if (leaving || e.Cancel) return;
        e.Cancel = true;
        Dispatcher.BeginInvoke(done);
    }
}
