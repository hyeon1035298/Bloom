using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Shell;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// A Bloom tool in a small window of its own, moved by its head and sized by its edges anywhere; near the launcher,
/// another tool or the screen's edge it pulls in (ToolDock). Dropped beside the launcher (or a tool attached to it)
/// it stays attached there: it moves, shows and hides with the launcher. Dropped away, it floats on its own and stays
/// when something else takes the focus, on top of other windows or not (its 항상 위 button).
internal sealed class ToolWindow : Window
{
    public readonly ITool Tool;
    private readonly ToolDock dock;
    private readonly SmoothBorder frame;
    private readonly SmoothBorder attachButton, topButton;
    private PopupMenu? noteMenu;

    /// right | left | bottom while laid out along that edge of the launcher, free while attached where it was put
    /// (Spot); null floating.
    public string? Edge { get; private set; }

    /// Attached where it was put: its place and size in dip at 100 % from the launcher's top-left.
    public ToolPlace? Spot { get; set; }

    /// The size it opens at, in dip at 100 %.
    public Size Opens => (Tool as IWholeTool)?.Opens ?? new(300, 360);

    /// Floating: above other windows.
    public bool OnTop { get; private set; } = true;

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// QA: what a group picture draws of it.
    public FrameworkElement FrameForQa => frame;

    public ToolWindow(ToolDock dock, ITool tool, string? edge, bool onTop)
    {
        this.dock = dock;
        Tool = tool;
        OnTop = onTop;
        Title = "Bloom " + tool.Name;
        (Width, Height) = (Opens.Width, Opens.Height);
        var least = (tool as IWholeTool)?.Least ?? new(160, 120);
        (MinWidth, MinHeight) = (least.Width, least.Height);
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;
        GlassFrame.Prepare(this);

        // head: the tool's glyph and name (the handle to drag it by), its own buttons, attach, on top, close
        var buttons = new StackPanel();
        var whole = tool as IWholeTool;
        SmoothBorder WindowKey(char glyph, string tip, Action click) => whole is null ? GlassFrame.HeadButton(glyph, tip, click) : GlassFrame.WholeButton(glyph, tip, click, whole.Look);
        if (tool.Head is { } own)
        {
            WindowChrome.SetIsHitTestVisibleInChrome(own, true);
            buttons.Children.Add(own);
        }
        attachButton = WindowKey(Undock, Tr("런처에서 떼기", "Detach from launcher"), () => dock.ToggleAttach(this));
        topButton = WindowKey('', Tr("항상 위", "Always on top"), () => SetOnTop(!OnTop));
        buttons.Children.Add(attachButton);
        buttons.Children.Add(topButton);
        buttons.Children.Add(WindowKey(G.Close, Tr("닫기", "Close"), () => dock.Close(this)));
        if (whole is not null)
        {
            buttons.Orientation = Orientation.Horizontal;
            whole.WindowButtons = buttons;
            whole.Grow = by => dock.Grow(this, by);
            frame = new SmoothBorder { Child = tool.View };
        }
        else
        {
            var head = GlassFrame.Head(tool.Glyph, tool.Name, buttons, out var name);
            if (tool is NotesTool notes) NoteHead(notes, head, (TextBlock)name, buttons);
            frame = GlassFrame.Frame(head, tool.View);
        }
        Content = frame;
        frame.LayoutTransform = Theme.Zoom; // its size follows the scale through ToolDock (attached ones from the launcher)
        SetEdge(edge);

        PreviewKeyDown += (_, e) =>
        {
            if (noteMenu?.HandleKey(e.Key) == true || whole?.TakesKey(e.Key) == true)
            {
                e.Handled = true;
                return;
            }
            if (e.Key != Key.Escape) return;
            e.Handled = dock.Escape(this);
        };
        Activated += (_, _) => dock.Activated(this);
        Deactivated += (_, _) => dock.Deactivated(this);
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this);
            Paint();
            HwndSource.FromHwnd(Handle)?.AddHook(WndProc);
            Glass.CloakFirstFrame(this);
        };
        Theme.Changed += Paint;
        Closed += (_, _) =>
        {
            Theme.Changed -= Paint;
            noteMenu?.Close();
            Tool.Closed();
            dock.Closed(this);
        };
    }

    /// The note's title takes the space of its list and window actions. They still follow
    /// this window's attachment, including a drag while the note stays open.
    private void NoteHead(NotesTool notes, Grid head, TextBlock name, StackPanel buttons)
    {
        var back = ToolUi.Button(G.Back, Tr("메모 목록", "Notes list"), notes.Back);
        WindowChrome.SetIsHitTestVisibleInChrome(back, true);
        back.Margin = new Thickness(-6, 0, 6, 0);
        head.Children.Remove(name);
        var caption = new DockPanel { Children = { back, name } };
        head.Children.Add(caption);
        SmoothBorder? more = null;
        more = ToolUi.Button('\uE712', Tr("더보기", "More"), OpenMenu);
        WindowChrome.SetIsHitTestVisibleInChrome(more, true);
        more.Margin = new Thickness(4, 0, 0, 0);
        buttons.Children.Insert(buttons.Children.Count - 1, more);
        notes.CaptionChanged += Update;
        Update();

        void Update()
        {
            string? title = notes.Caption;
            string captionText = title ?? notes.Name;
            if (name.Text != captionText)
            {
                name.Text = captionText;
                Title = "Bloom " + captionText;
            }
            back.Visibility = more.Visibility = title is null ? Visibility.Collapsed : Visibility.Visible;
            WindowKeys();
        }

        void OpenMenu() => (noteMenu ??= new PopupMenu()).Open(NoteActions(notes), more);
    }

    private List<ActionItem> NoteActions(NotesTool notes)
    {
        var actions = new List<ActionItem>
        {
            new() { Glyph = G.Add, Title = Tr("새 메모", "New note"), Run = notes.New },
            new() { Glyph = Edge is null ? DockOn : Undock, Title = (string)attachButton.ToolTip, Run = () => dock.ToggleAttach(this) },
        };
        if (Edge is null)
            actions.Add(new() { Glyph = '', Title = (string)topButton.ToolTip, Note = OnTop ? Tr("켜짐", "On") : Tr("꺼짐", "Off"), Run = () => SetOnTop(!OnTop) });
        actions.Add(new() { Title = "" });
        actions.Add(new() { Glyph = G.Delete, Title = Tr("지우기", "Delete"), Note = Tr("휴지통으로", "To Recycle Bin"), Danger = true, Run = notes.DeleteOpen });
        return actions;
    }

    private void WindowKeys()
    {
        bool inMenu = Tool is NotesTool { State: not null };
        attachButton.Visibility = inMenu ? Visibility.Collapsed : Visibility.Visible;
        topButton.Visibility = !inMenu && Edge is null ? Visibility.Visible : Visibility.Collapsed;
    }

    private Win32.POINT grab; // where the mouse holds the window, from its top-left corner, while it is dragged

    // the attach button: attached, 떼기 (a window coming out); floating, 붙이기 (docked on the right) — not a pin, so it
    // never looks like 항상 위
    private const char Undock = '\uE8A7', DockOn = '\uE90D';

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (dock.KeepLook(hwnd, msg, wParam) is { } kept)
        {
            handled = true;
            return kept;
        }
        // a drag or a resize starts: the attached tools laid out along an edge stay where they are from now on
        if (msg == Win32.WM_ENTERSIZEMOVE)
        {
            if (Edge is not null) dock.Freeze();
            Win32.GetCursorPos(out var c);
            var start = Rect;
            grab = new Win32.POINT { X = c.X - start.Left, Y = c.Y - start.Top };
        }
        if (msg is Win32.WM_MOVING or Win32.WM_SIZING)
        {
            // while dragged or sized: the edges that move pull to the edges nearby (other tools, the launcher, the screen).
            // A drag works from where the mouse is, not from the rectangle Windows offers: that one starts from the last
            // snapped place, so a slow drag kept snapping back to a screen's edge and never reached the next monitor.
            var r = System.Runtime.InteropServices.Marshal.PtrToStructure<Win32.RECT>(lParam);
            if (msg == Win32.WM_MOVING)
            {
                Win32.GetCursorPos(out var c);
                int w = r.Right - r.Left, h = r.Bottom - r.Top;
                r = new Win32.RECT { Left = c.X - grab.X, Top = c.Y - grab.Y, Right = c.X - grab.X + w, Bottom = c.Y - grab.Y + h };
                dock.Magnet(this, ref r);
            }
            if (msg == Win32.WM_MOVING || dock.MagnetEdges(this, (int)wParam.ToInt64(), ref r))
            {
                System.Runtime.InteropServices.Marshal.StructureToPtr(r, lParam, false);
                handled = true;
                return new IntPtr(1);
            }
        }
        if (msg == Win32.WM_EXITSIZEMOVE) Dispatcher.BeginInvoke(() => dock.Moved(this)); // dropped: attached there or floating
        return IntPtr.Zero;
    }

    /// Attached (an edge, or free) or floating (null): the buttons and the frame follow.
    public void SetEdge(string? edge)
    {
        Edge = edge;
        if (edge != "free") Spot = null;
        ((TextBlock)attachButton.Child).Text = (edge is null ? DockOn : Undock).ToString();
        attachButton.ToolTip = edge is null ? Tr("런처에 붙이기", "Attach to launcher") : Tr("런처에서 떼기", "Detach from launcher");
        WindowKeys();
        Paint();
    }

    public void SetOnTop(bool on)
    {
        OnTop = on;
        if (Edge is null) Topmost = on;
        Paint();
        dock.Save();
    }

    private void Paint()
    {
        if (Tool is IWholeTool whole) GlassFrame.PaintWhole(this, whole.Look);
        else GlassFrame.Paint(this, frame);
        if (topButton is GlyphKey key) key.Lit = OnTop;
        else ((TextBlock)topButton.Child).Foreground = OnTop ? Theme.P.Accent : Theme.P.TextDim;
    }

    /// The window's place on the screen, in physical pixels.
    public Win32.RECT Rect
    {
        get
        {
            Win32.GetWindowRect(Handle, out var r);
            return r;
        }
    }

    /// Puts the window at a place in physical pixels (attached: sized by the launcher).
    public void PlaceAt(int x, int y, int w, int h) =>
        Win32.SetWindowPos(Handle, Topmost ? Win32.HWND_TOPMOST : Win32.HWND_NOTOPMOST, x, y, w, h, Win32.SWP_NOACTIVATE);
}
