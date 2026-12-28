using System;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Shell;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Space;

internal sealed partial class SpaceWindow
{
    private const double HeadHeight = 60, Edge = GlassFrame.CardEdge;
    private readonly SmoothBorder frame = new();
    private readonly StackPanel crumbs = Line(), drives = Line(), legend = Line();
    private readonly TextBlock folderSize = Theme.T("", 12.5, Theme.P.TextFaint);
    private readonly TextBlock warning = Theme.T("", 12.5, Theme.P.Warn);
    private readonly TextBlock hoverText = Theme.T("", 12.5, Theme.P.TextDim);
    private readonly WorkLine work = new();
    private readonly TreemapView map = new();
    private readonly FrameworkElement empty = EmptyState.Line(new EmptyWords(G.Folder, Tr("폴더가 비어 있습니다", "This folder is empty")), _ => { });
    private readonly ToastCard toast = new(), failure = new();
    private readonly Grid dismiss = new() { Visibility = Visibility.Collapsed };
    private string scanStatus = "";

    private static StackPanel Line() => new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

    private void Layout()
    {
        void Zoom() => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
        var buttons = new WindowButtons(this, Zoom) { Margin = new Thickness(12, 0, 0, 0) };
        buttons.Grow();
        var snap = new SnapMaxButton(this, () => buttons.Zoom, Zoom, buttons.ZoomHover);
        var root = new Grid();
        var shape = new WindowShape(this, root, () => HeadHeight);
        var panel = new DockPanel();
        panel.Children.Add(Above(Head(buttons)));
        panel.Children.Add(Above(work));
        panel.Children.Add(Above(Strip(drives, new Thickness(16, 0, 16, 12))));
        panel.Children.Add(Above(new PartLine()));
        var foot = Foot();
        DockPanel.SetDock(foot, Dock.Bottom);
        panel.Children.Add(foot);
        var rule = new PartLine();
        DockPanel.SetDock(rule, Dock.Bottom);
        panel.Children.Add(rule);

        // Two independent cards, rather than GlassFrame.Frame's single one below a short caption.
        var middle = new DockPanel();
        var files = new ContentCard(new Thickness(Edge / 2, 0, Edge, 0)) { Child = Files(), Width = 340 };
        DockPanel.SetDock(files, Dock.Right);
        middle.Children.Add(files);
        var between = new PartLine(upright: true);
        DockPanel.SetDock(between, Dock.Right);
        middle.Children.Add(between);
        var body = MapBody();
        middle.Children.Add(new ContentCard(new Thickness(Edge, 0, Edge / 2, 0)) { Child = body });
        panel.Children.Add(middle);
        frame.Child = panel;
        root.Children.Add(frame);
        root.Children.Add(Notices());
        Content = root;
        Theme.Scaled(this, root);

        void Paint()
        {
            shape.Apply();
            SheetPaint.Piece(frame, shape.Fill, WindowState == WindowState.Maximized ? 0 : Radii.Window);
            double pad = StyleForm.Now.Bands.Card ? Edge : 20;
            body.Margin = new Thickness(pad, 0, pad, 0);
            map.Redraw();
            Legend();
        }
        void Repaint()
        {
            Paint();
            Drives();
            Big();
        }
        Paint();
        SourceInitialized += (_, _) =>
        {
            Paint();
            snap.Attach();
            Glass.CloakFirstFrame(this);
        };
        StateChanged += (_, _) => Paint();
        Theme.Changed += Repaint;
        Closed += (_, _) => Theme.Changed -= Repaint;
    }

    private static FrameworkElement Above(FrameworkElement item)
    {
        DockPanel.SetDock(item, Dock.Top);
        return item;
    }

    private Grid Head(WindowButtons buttons)
    {
        var controls = Line();
        var pick = (InvokeBorder)ActionButton.Make(Tr("폴더 고르기", "Select Folder"), false, PickFolder);
        pick.TakeKeyboard();
        controls.Children.Add(pick);
        var again = ToolUi.Button(G.Refresh, Tr("다시 재기 (F5)", "Rescan (F5)"), Rescan);
        again.Margin = new Thickness(ActionButton.Gap, 0, 0, 0);
        controls.Children.Add(again);
        controls.Children.Add(buttons);
        WindowChrome.SetIsHitTestVisibleInChrome(controls, true);
        var head = GlassFrame.Head(G.Folder, Title, controls, out var name);
        head.Height = HeadHeight;
        head.Margin = new Thickness(24, 0, Edge, 0);
        ((TextBlock)name).FontSize = 21;
        return head;
    }

    private DockPanel MapBody()
    {
        var body = new DockPanel();
        var path = new DockPanel { Height = 44 };
        var back = new InvokeBorder(Up)
        {
            Width = 32,
            Height = 32,
            VerticalAlignment = VerticalAlignment.Center,
            Role = () => Radii.Control(32),
            ToolTip = Tr("위로 (Backspace)", "Up (Backspace)"),
            Child = Theme.Glyph(G.Back, 16, Theme.P.TextDim),
        };
        back.TakePointer(plane: true);
        back.TakeKeyboard();
        path.Children.Add(back);
        var scroll = Strip(crumbs, default);
        scroll.ScrollChanged += (_, e) =>
        {
            if (e.ExtentWidthChange != 0 || e.ViewportWidthChange != 0) scroll.ScrollToRightEnd();
        };
        path.Children.Add(scroll);
        body.Children.Add(Above(path));
        warning.Margin = new Thickness(6, 0, 6, 8);
        warning.Visibility = Visibility.Collapsed;
        body.Children.Add(Above(warning));
        var key = Strip(legend, default);
        key.Height = 40;
        DockPanel.SetDock(key, Dock.Bottom);
        body.Children.Add(key);
        var plot = new Grid();
        plot.Children.Add(map);
        empty.Visibility = Visibility.Collapsed;
        empty.HorizontalAlignment = HorizontalAlignment.Center;
        plot.Children.Add(empty);
        body.Children.Add(plot);
        return body;
    }

    private static ScrollViewer Strip(StackPanel content, Thickness margin)
    {
        var view = new ScrollViewer
        {
            Margin = margin,
            Content = content,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
        };
        view.PreviewMouseWheel += (_, e) =>
        {
            if (view.ScrollableWidth <= 0) return;
            view.ScrollToHorizontalOffset(view.HorizontalOffset - e.Delta);
            e.Handled = true;
        };
        return view;
    }

    private void Crumbs()
    {
        crumbs.Children.Clear();
        if (current is null) return;
        var whole = new DirectoryInfo(current.Path);
        bigTitle.Text = whole.Name.TrimEnd('\\');
        bigTitle.ToolTip = whole.FullName;
        for (var part = whole; part is not null; part = part.Parent)
        {
            string target = part.FullName;
            string name = part.Name.TrimEnd('\\');
            if (part == whole)
            {
                var here = Theme.T(name, 14, Theme.P.Text, Theme.Semi, false);
                here.Margin = new Thickness(6, 0, 12, 0);
                crumbs.Children.Add(here);
                crumbs.Children.Add(folderSize);
                continue;
            }
            var step = new InvokeBorder(() => GoTo(target))
            {
                Child = Theme.T(name, 14, Theme.P.TextDim, Theme.Medium, false),
                Padding = new Thickness(6, 4, 6, 4),
                Role = () => Radii.Control(28),
                ToolTip = target,
            };
            step.TakePointer(plane: true);
            step.TakeKeyboard();
            crumbs.Children.Insert(0, Theme.Glyph(G.Right, 9, Theme.P.TextFaint));
            crumbs.Children.Insert(0, step);
        }
    }

    private void Legend()
    {
        legend.Children.Clear();
        foreach (var kind in map.Kinds)
        {
            legend.Children.Add(Dot(kind));
            var text = Theme.T(kind.Label, 12.5, Theme.P.TextFaint, ellipsis: false);
            text.Margin = new Thickness(6, 0, 16, 0);
            legend.Children.Add(text);
        }
    }

    private DockPanel Foot()
    {
        var keys = Line();
        void Hint(string label, string key)
        {
            var name = Theme.T(label, 12.5, Theme.P.TextDim, ellipsis: false);
            name.Margin = new Thickness(16, 0, 2, 0);
            keys.Children.Add(name);
            keys.Children.Add(Keys.Caps(key));
        }
        Hint(Tr("폴더 열기", "Open Folder"), "Enter");
        Hint(Tr("위로", "Up"), "Backspace");
        Hint(Tr("다시 재기", "Rescan"), "F5");
        var foot = new DockPanel { Height = 40, Margin = new Thickness(20, 0, 20, 0) };
        DockPanel.SetDock(keys, Dock.Right);
        foot.Children.Add(keys);
        foot.Children.Add(hoverText);
        return foot;
    }

    private StackPanel Notices()
    {
        var panel = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom, HorizontalAlignment = HorizontalAlignment.Center, MaxWidth = 520, Margin = new Thickness(0, 0, 0, 48) };
        panel.Children.Add(toast);
        failure.Padding = new Thickness(14, 8, 44, 8);
        dismiss.Margin = new Thickness(0, 6, 0, 0);
        dismiss.Children.Add(failure);
        var close = ToolUi.Button(G.Close, Tr("닫기", "Close"), Dismiss);
        close.HorizontalAlignment = HorizontalAlignment.Right;
        close.Margin = new Thickness(0, 0, 6, 0);
        dismiss.Children.Add(close);
        panel.Children.Add(dismiss);
        return panel;
    }

    private void Dismiss()
    {
        failure.TakeOff();
        dismiss.Visibility = Visibility.Collapsed;
    }

    private void Tell(string words, bool hold = false)
    {
        if (!hold)
        {
            toast.Say(words);
            return;
        }
        dismiss.Visibility = Visibility.Visible;
        failure.Hold(words);
        Announcements.Say(dismiss, words, "toast");
    }
}
