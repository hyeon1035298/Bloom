using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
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
    private readonly Border front;
    private readonly ToolHead? head; // null: the tool draws the whole of its window
    private PopupMenu? noteMenu;

    /// right | left | bottom while laid out along that edge of the launcher, free while attached where it was put
    /// (Spot); null floating.
    public string? Edge { get; private set; }

    /// A manually attached tool's position and size in dip at 100%, relative to the edge it follows.
    public ToolPlace? Spot { get; set; }

    /// The attached box before the monitor moved it, including an automatic row or column not yet pinned.
    public Win32.RECT BeforeClamp { get; set; }
    public double? OpenHeight => (Tool as IWholeTool)?.OpenHeight;

    /// Whole dip added for the open panel. This belongs to the window across pinning and detaching.
    public int Grown { get; set; }
    public void Cut(int dip) => Grown = Math.Max(0, Grown - Math.Max(0, dip));

    /// The size it opens at, in dip at 100 %.
    public Size Opens => (Tool as IWholeTool)?.Opens ?? new(300, 360);

    /// Floating: above other windows.
    public bool OnTop { get; private set; }

    public IntPtr Handle => new WindowInteropHelper(this).Handle;

    /// How the head writes the tool's name (hidden, small or large); nothing else in the window moves with it.
    public HomeHead NameSize
    {
        get => head?.Size ?? HomeHead.None;
        set
        {
            if (head is not null) head.Size = value;
        }
    }

    /// QA: what a group picture draws of it.
    public FrameworkElement FrameForQa => frame;

    internal void RefreshNameSize() => NameSize = Settings.Current.ToolTitleSize switch
    {
        "none" => HomeHead.None,
        "large" => HomeHead.Large,
        _ => HomeHead.Small,
    };

    public ToolWindow(ToolDock dock, ITool tool, string? edge, bool onTop)
    {
        this.dock = dock;
        Tool = tool;
        OnTop = onTop;
        Title = "Bloom " + tool.Name;
        (Width, Height) = (Opens.Width, Opens.Height);
        var least = (tool as IWholeTool)?.Least ?? new(160, 120);
        (MinWidth, MinHeight) = (least.Width, least.Height);
        ShowActivated = false;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -32000;
        Top = -32000;
        GlassFrame.Prepare(this);

        // The same window keys on every tool. Reserve the middle slot while attached so
        // a second click on the attach key can undo the first.
        var buttons = new StackPanel();
        var whole = tool as IWholeTool;
        if (whole is not null && tool.Head is { } own)
        {
            WindowChrome.SetIsHitTestVisibleInChrome(own, true);
            buttons.Children.Add(own);
        }
        attachButton = ToolHead.Key(Undock, Tr("런처에서 떼기", "Detach from launcher"), () => dock.ToggleAttach(this));
        topButton = ToolHead.TopKey(() => SetOnTop(!OnTop), out front);
        ((InvokeBorder)topButton).IsOn = () => OnTop;
        ButtonPress.On(topButton, PaintTop);
        buttons.Children.Add(attachButton);
        buttons.Children.Add(new Border { Width = topButton.Width, Child = topButton });
        buttons.Children.Add(ToolHead.Key(G.Close, CloseKey.Tip, () => dock.Close(this)));
        if (whole is not null)
        {
            buttons.Orientation = Orientation.Horizontal;
            whole.WindowButtons = buttons;
            whole.Grow = () => dock.Grow(this);
            frame = new SmoothBorder { Child = tool.View };
        }
        else
        {
            head = new ToolHead(tool.Glyph, tool.Name, tool.Head, buttons);
            RefreshNameSize();
            if (tool is NotesTool notes) NoteHead(notes, head, buttons);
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
        CloseKey.On(this, () => dock.Close(this));
        // The caption uses non-client messages, not this press. Keep the launcher in
        // place for the attach key too, until its click has actually been delivered.
        PreviewMouseDown += (_, e) =>
        {
            if (e.ChangedButton != MouseButton.Left || !attachButton.IsMouseOver) dock.Pressed(this);
        };
        Activated += (_, _) => dock.Activated(this);
        Deactivated += (_, _) =>
        {
            captionPress = moving = justDetached = false;
            dock.Left();
        };
        SourceInitialized += (_, _) =>
        {
            Glass.ToolWindow(this, ShowInTaskbar);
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

    /// An open note keeps the window keys. When the five keys no longer fit beside Back,
    /// only the note's own view switch moves into More.
    private void NoteHead(NotesTool notes, ToolHead head, StackPanel buttons)
    {
        var back = ToolHead.Key(G.Back, Tr("메모 목록", "Notes list"), notes.Back);
        SmoothBorder? more = null;
        more = ToolHead.Key('\uE712', Tr("더보기", "More"), OpenMenu);
        buttons.Children.Insert(0, more);
        notes.CaptionChanged += Update;
        head.SizeChanged += (_, _) => Fit();
        Update();

        void Fit() => notes.FoldViewSwitch(!head.RoomForKeys(5 * more.Width));

        void Update()
        {
            string? title = notes.Caption;
            string captionText = title ?? notes.Name;
            if (head.Title != captionText)
            {
                head.Title = captionText;
                Title = "Bloom " + captionText;
            }
            head.Lead(title is null ? null : back);
            more.Visibility = title is null ? Visibility.Collapsed : Visibility.Visible;
            Fit();
        }

        void OpenMenu() => (noteMenu ??= new PopupMenu()).Open(NoteActions(notes), more);
    }

    private static List<ActionItem> NoteActions(NotesTool notes)
    {
        var actions = new List<ActionItem>
        {
            new() { Glyph = G.Add, Title = Tr("새 메모", "New note"), Run = notes.New },
        };
        if (notes.FoldedSwitch is { } toggle) actions.Add(toggle);
        actions.Add(new() { Title = "" });
        actions.Add(new() { Glyph = G.Delete, Title = Tr("휴지통으로 보내기", "Move to Recycle Bin"), Run = notes.DeleteOpen });
        return actions;
    }

    private Win32.POINT grab; // where the mouse holds the window, from its top-left corner, while it is dragged
    private Win32.RECT start;
    private bool captionPress, moving, justDetached;

    // Windows transfers activation before delivering the mouse press. Keyboard
    // activation alone (including Alt+Tab) is not a visit to the launcher.
    public bool HoldsLauncher => captionPress || moving || justDetached ||
        attachButton.IsMouseOver && Mouse.LeftButton == MouseButtonState.Pressed;

    private const char Undock = G.NewWindow;

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (dock.KeepLook(hwnd, msg, wParam) is { } kept)
        {
            handled = true;
            return kept;
        }
        if (msg == Win32.WM_NCRBUTTONDOWN) dock.Pressed(this);
        if (msg == Win32.WM_NCLBUTTONDOWN)
        {
            captionPress = true;
            Dispatcher.BeginInvoke(() =>
            {
                if (!captionPress || Mouse.LeftButton != MouseButtonState.Released) return;
                captionPress = false;
                dock.Pressed(this);
            });
        }
        if (msg == Win32.WM_NCLBUTTONUP && captionPress)
        {
            captionPress = false;
            dock.Pressed(this);
        }
        if (msg == Win32.WM_ENTERSIZEMOVE)
        {
            captionPress = false;
            moving = true;
            Win32.GetCursorPos(out var c);
            start = Rect;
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
        if (msg == Win32.WM_EXITSIZEMOVE) Dispatcher.BeginInvoke(() =>
        {
            moving = false;
            if (!IsVisible) return;
            if (Rect.Equals(start)) dock.Pressed(this);
            else dock.Moved(this, start);
        });
        return IntPtr.Zero;
    }

    /// Attached (an edge, or free) or floating (null): the buttons and the frame follow.
    public void SetEdge(string? edge)
    {
        bool released = Edge is not null && edge is null && IsActive;
        Edge = edge;
        if (edge != "free") Spot = null;
        if (edge is "right" or "left" or "bottom") Grown = 0;
        bool detached = edge is null;
        Topmost = !detached || OnTop;
        if (ShowInTaskbar != detached)
        {
            bool active = IsActive;
            if (Handle != IntPtr.Zero) Glass.TaskbarButton(Handle, detached);
            ShowInTaskbar = detached;
            if (active && !IsActive) Unattended.Activate(this);
        }
        justDetached = released;
        ((TextBlock)attachButton.Child).Text = (edge is null ? ToolHead.Dock : Undock).ToString();
        attachButton.ToolTip = edge is null ? Tr("런처에 붙이기", "Attach to launcher") : Tr("런처에서 떼기", "Detach from launcher");
        topButton.Visibility = detached ? Visibility.Visible : Visibility.Collapsed;
        Paint();
    }

    public void SetOnTop(bool on)
    {
        bool changed = OnTop != on;
        OnTop = on;
        if (Edge is null) Topmost = on;
        Paint();
        if (changed) InvokeBorder.Toggled(topButton, on);
        dock.Save();
    }

    private void Paint()
    {
        GlassFrame.Paint(this, frame);
        PaintTop(topButton.IsMouseOver);
    }

    private void PaintTop(bool over)
    {
        var p = Theme.P;
        topButton.Background = OnTop ? over ? p.TileOnHover : p.TileOn : over ? p.Hover : System.Windows.Media.Brushes.Transparent;
        front.BorderBrush = OnTop ? p.Text : p.TextDim;
        front.Background = OnTop ? p.Text : Brushes.Transparent;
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
