using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Ui;
using Bloom.Ui.Board;

namespace Bloom.App;

/// `--qa-set board`'s live card step (board-5-*): plain controls (a check box, a text box, a button) hosted in two cards'
/// bodies through BoardUiLayer, the first partly under a sticky, the second turned and crossed by a pen stroke. Written to
/// board.txt: what the pointer hits at chosen points, the layer's input per tool and with Space held, where the focus goes
/// and what the board's keys do after presses raised on the controls (RaiseEvent and automation peers, no real input),
/// the wheel over a text box, the live set at 100%, 50%, 200% and 30% (pictures below 35%), the export, and the content
/// height the layer reports.
internal static partial class Captures
{
    private static async Task BoardLiveLayer(BoardWindow window, string dir, StringBuilder log, string firstId, string secondId, string coverId)
    {
        var state = window.StateForQa;
        var surface = window.SurfaceForQa;
        var layer = surface.UiLayer;
        double z = state.NextZ();
        var ops = new List<BoardOp>
        {
            Moved(state, firstId, -1400, -900, 300, 230, 0, z),
            Moved(state, secondId, -1030, -900, 300, 230, 6, z + 1),
            Moved(state, coverId, -1210, -730, 180, 140, 0, z + 2),
        };
        state.ApplyOps(ops);
        var first = state.FindLiveItem(firstId)!;
        var second = state.FindLiveItem(secondId)!;
        var stroke = new BoardStroke
        {
            Id = BoardOpFactory.NewId(),
            Tool = StrokeTool.Pen,
            ColorHex = "#E5484D",
            Width = 4,
            Points = [.. Enumerable.Range(0, 24).Select(i => new StrokePoint(second.X - 40 + (i * 16), second.Y + 110 + (Math.Sin(i * 0.6) * 30), 0.5))],
            CreatedAt = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds(),
        };
        state.ApplyOps([state.Session.Ops.UpsertStroke(stroke, BoardOpFactory.NewBatchId())]);
        state.ClearSelection();

        var one = new LiveSample(Tr("출시 체크리스트", "Launch checklist"));
        var two = new LiveSample(Tr("피드백", "Feedback"));
        var heights = new List<string>();
        layer.ContentHeightChanged += (id, h) => heights.Add($"{(id == firstId ? "first" : "second")} {h:0}");
        layer.Host(firstId, one.Root, new LiveSamplePicture(Tr("출시 체크리스트", "Launch checklist")));
        layer.Host(secondId, two.Root, new LiveSamplePicture(Tr("피드백", "Feedback")));

        var middle = new Point(-1040, -790);
        await ViewAt(state, surface, middle, 1.0);
        log.AppendLine($"live 100%: {LiveNames(layer, firstId, secondId)}, layer input {layer.IsHitTestVisible}, heights {string.Join(", ", heights)}");

        // what the pointer would hit (InputHitTest: the layer's clip, the cards above, the markup over it)
        var hits = new List<string>
        {
            "first check box " + HitAt(surface, one.Check),
            "first text box " + HitAt(surface, one.Text),
            "first button " + HitAt(surface, one.Button),
            "first title text " + HitAt(surface, one.Title),
            "first header " + HitName(surface, surface.WorldToScreen(new Point(first.X + 60, first.Y + 13))),
            "first body blank " + HitName(surface, surface.WorldToScreen(new Point(first.X + 6, first.Y + first.H - 8))),
            "first under the sticky " + HitName(surface, surface.WorldToScreen(new Point(-1180, -700))),
            "second check box " + HitAt(surface, two.Check),
            "second under the stroke " + HitName(surface, StrokeOver(surface, stroke, two.Root)),
        };
        log.AppendLine("hit: " + string.Join(" | ", hits));

        // the layer's input per tool, and with Space held
        var perTool = new List<string>();
        foreach (var tool in new[] { BoardTool.Pen, BoardTool.Highlighter, BoardTool.Eraser, BoardTool.Laser, BoardTool.Hand, BoardTool.Sticky, BoardTool.Select })
        {
            state.SetTool(tool);
            await Task.Delay(30);
            perTool.Add($"{tool} {layer.IsHitTestVisible} ({HitAt(surface, one.Check)})");
        }
        RaiseKey(surface, surface, Key.Space, down: true);
        perTool.Add($"Space held {layer.IsHitTestVisible}");
        RaiseKey(surface, surface, Key.Space, down: false);
        perTool.Add($"Space up {layer.IsHitTestVisible}");
        log.AppendLine("input: " + string.Join(" | ", perTool));

        // presses raised on the controls: the control takes them, the selection stays; text bubbles to the surface
        state.SetSelection([secondId], secondId);
        bool reached = false, reachedHandled = false;
        MouseButtonEventHandler probe = (_, e) =>
        {
            reached = true;
            reachedHandled = e.Handled;
        };
        surface.AddHandler(UIElement.MouseDownEvent, probe, handledEventsToo: true);
        var press = new List<string>();
        foreach (var (name, target) in new (string, UIElement)[] { ("check box", one.Check), ("text box", one.Text) })
        {
            reached = false;
            FocusManager.SetFocusedElement(window, null); // logical focus is only moved where there is none (the window is never active)
            RaisePress(target);
            bool boardTook = surface.IsMouseCaptured;
            if (Mouse.Captured is not null) Mouse.Capture(null);
            press.Add($"{name}: handled by the control {reached && reachedHandled && !boardTook}, board took it {boardTook}, focus {FocusName(window)}, selection {string.Join(",", state.SelectedItemIds.Select(id => id == secondId ? "second" : id))}");
        }
        reached = false;
        RaisePress(one.Title);
        bool surfaceTook = surface.IsMouseCaptured;
        RaiseKey(surface, surface, Key.Escape, down: true); // ends the drag the press began (the press used the real pointer's place)
        press.Add($"title text: surface reached {reached}, surface took it (drag begun) {surfaceTook}, ended {!surface.IsMouseCaptured}");
        surface.RemoveHandler(UIElement.MouseDownEvent, probe);
        log.AppendLine("press: " + string.Join(" | ", press));

        // the board's keys from inside the card, then Esc back to the board
        state.SetSelection([secondId], secondId);
        one.Check.Focus();
        var keys = new List<string>();
        RaiseKey(surface, one.Check, Key.P, down: true);
        keys.Add($"P from the check box: tool {state.Tool}");
        RaiseKey(surface, one.Check, Key.Delete, down: true);
        keys.Add($"Delete from the check box: second card {(state.FindLiveItem(secondId) is null ? "deleted" : "kept")}");
        RaiseKey(surface, two.Check, Key.Space, down: true);
        keys.Add($"Space from the second check box: layer input {layer.IsHitTestVisible}");
        RaiseKey(surface, two.Check, Key.Space, down: false);
        if (Mouse.Captured is not null) Mouse.Capture(null);
        keys.Add($"Space up: second checked {two.Check.IsChecked}");
        bool escTaken = RaiseKey(surface, one.Check, Key.Escape, down: true);
        keys.Add($"Esc from the check box: taken by the board {escTaken}");
        RaiseKey(surface, surface, Key.P, down: true);
        keys.Add($"P from the board: tool {state.Tool}");
        state.SetTool(BoardTool.Select);
        log.AppendLine("keys: " + string.Join(" | ", keys));

        // automation: the button's click and the check box's toggle run, the selection stays
        int clicks = 0;
        one.Button.Click += (_, _) => clicks++;
        ((IInvokeProvider)new ButtonAutomationPeer(one.Button).GetPattern(PatternInterface.Invoke)!).Invoke();
        ((IToggleProvider)new CheckBoxAutomationPeer(one.Check).GetPattern(PatternInterface.Toggle)!).Toggle();
        one.Text.Text = Tr("배너 문구 확인", "Check the banner copy");
        await Task.Delay(100);
        log.AppendLine($"automation: clicks {clicks}, checked {one.Check.IsChecked}, selection {string.Join(",", state.SelectedItemIds.Select(id => id == secondId ? "second" : id))}");
        state.ClearSelection();

        // the wheel over the text box zooms the board (the text box's scroller never gets it)
        double before = state.Viewport.Zoom;
        var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, 120) { RoutedEvent = UIElement.PreviewMouseWheelEvent };
        one.Text.RaiseEvent(wheel);
        log.AppendLine(string.Create(CultureInfo.InvariantCulture, $"wheel over the text box: zoom {before:0.###} to {state.Viewport.Zoom:0.###}, taken by the board {wheel.Handled}"));

        await ViewAt(state, surface, middle, 1.0);
        Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, "board-5-live-100.png"));
        foreach (var (zoom, name) in new[] { (0.5, "50"), (2.0, "200"), (0.3, "30") })
        {
            await ViewAt(state, surface, zoom == 2.0 ? new Point(first.X + 150, first.Y + 120) : middle, zoom);
            log.AppendLine($"live {name}%: {LiveNames(layer, firstId, secondId)}");
            Shots.Save((FrameworkElement)window.Content, Path.Combine(dir, $"board-5-live-{name}.png"));
        }

        // the content grows: the layer reports the new height after layout
        heights.Clear();
        await ViewAt(state, surface, middle, 1.0);
        one.Panel.Children.Add(Theme.T(Tr("한 줄 더", "One more line"), 13, Theme.P.Text));
        await Task.Delay(300);
        log.AppendLine($"height: reported {string.Join(", ", heights)}, now {layer.ContentHeight(firstId):0}");

        // the PNG export draws live cards as their pictures
        string export = Path.Combine(dir, "board-5-live-export.png");
        await surface.ExportFrameAsync(new BoardFrameExport(state.BoardId, null, state.Doc, state.BoardDir, export), CancellationToken.None);
        log.AppendLine($"export: {File.Exists(export)}");

        layer.Remove(firstId);
        layer.Remove(secondId);
        log.AppendLine($"removed: hosted {layer.Count}, live {layer.LiveIds.Count}");
    }

    private static BoardOp Moved(BoardUiState state, string id, double x, double y, double w, double h, double rotation, double z)
    {
        var item = BoardJson.Clone(state.FindLiveItem(id)!);
        (item.X, item.Y, item.W, item.H, item.Rotation, item.Z) = (x, y, w, h, rotation, z);
        return state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId());
    }

    private static async Task ViewAt(BoardUiState state, WpfBoardSurface surface, Point world, double zoom)
    {
        state.Viewport.SetZoom(zoom);
        state.Viewport.PanX = (surface.ActualWidth * 0.5) - (world.X * state.Viewport.Zoom);
        state.Viewport.PanY = (surface.ActualHeight * 0.5) - (world.Y * state.Viewport.Zoom);
        state.NotifyViewportChanged();
        await Task.Delay(400);
    }

    private static string LiveNames(BoardUiLayer layer, string firstId, string secondId) =>
        "[" + string.Join(",", layer.LiveIds.Select(id => id == firstId ? "first" : id == secondId ? "second" : id).Order(StringComparer.Ordinal)) + "]";

    private static string HitAt(WpfBoardSurface surface, FrameworkElement element) =>
        HitName(surface, element.TranslatePoint(new Point(element.ActualWidth * 0.5, element.ActualHeight * 0.5), surface));

    /// The element the pointer would reach at `screen` (surface coordinates), named by the nearest control or panel.
    private static string HitName(WpfBoardSurface surface, Point screen)
    {
        if (surface.InputHitTest(screen) is not DependencyObject hit) return "nothing";
        string? text = null, blank = null;
        for (var node = hit; node is not null and not WpfBoardSurface; node = VisualTreeHelper.GetParent(node))
        {
            if (node is System.Windows.Controls.Primitives.TextBoxBase or System.Windows.Controls.Primitives.ButtonBase) return node.GetType().Name;
            if (node is TextBlock) text ??= nameof(TextBlock);
            if (node is Border { Tag: LiveSample.Tag }) blank = "card body (blank)";
        }
        return text ?? blank ?? (hit is WpfBoardSurface ? nameof(WpfBoardSurface) : hit.GetType().Name);
    }

    /// A point on the stroke's line inside the second card's content.
    private static Point StrokeOver(WpfBoardSurface surface, BoardStroke stroke, FrameworkElement content)
    {
        var box = new Rect(content.TranslatePoint(new Point(0, 0), surface), content.TranslatePoint(new Point(content.ActualWidth, content.ActualHeight), surface));
        foreach (var p in stroke.Points)
        {
            var screen = surface.WorldToScreen(new Point(p.X, p.Y));
            if (box.Contains(screen) && screen.X > box.X + 40) return screen;
        }
        return box.TopLeft;
    }

    private static void RaisePress(UIElement target) =>
        target.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = UIElement.MouseDownEvent });

    /// The window's tunnelling handler and then the bubbling one, as a key pressed with `target` focused would run them;
    /// true when one of them took the key.
    private static bool RaiseKey(WpfBoardSurface surface, UIElement target, Key key, bool down)
    {
        if (PresentationSource.FromVisual(surface) is not { } source) return false;
        var preview = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = down ? Keyboard.PreviewKeyDownEvent : Keyboard.PreviewKeyUpEvent };
        target.RaiseEvent(preview);
        if (preview.Handled) return true;
        var bubble = new KeyEventArgs(Keyboard.PrimaryDevice, source, Environment.TickCount, key) { RoutedEvent = down ? Keyboard.KeyDownEvent : Keyboard.KeyUpEvent };
        target.RaiseEvent(bubble);
        return bubble.Handled;
    }

    /// The window's focused element (logical focus: the window is off the screen and never active, so keyboard focus
    /// itself may stay elsewhere) and the keyboard's, by type.
    private static string FocusName(Window window)
    {
        var logical = FocusManager.GetFocusedElement(window);
        var keyboard = Keyboard.FocusedElement;
        return $"{logical?.GetType().Name ?? "none"} (keyboard {keyboard?.GetType().Name ?? "none"})";
    }

    /// The controls one card hosts: a title, a check box, a text box and a button on the card's own colour.
    private sealed class LiveSample
    {
        /// Marks the sample's root, so a hit on its blank part is named as such.
        public const string Tag = "live-sample";

        public LiveSample(string title)
        {
            var colors = BoardCanvasColors.FromTheme();
            Title = Theme.T(title, 14, Theme.P.Text, Theme.Semi);
            Check = new CheckBox { Content = Tr("로고 크기 확인", "Check the logo size"), Foreground = Theme.P.Text, Margin = new Thickness(0, 10, 0, 0) };
            Text = new TextBox { Margin = new Thickness(0, 10, 0, 0), MinHeight = 26 };
            Button = new Button { Content = Tr("보내기", "Send"), Margin = new Thickness(0, 10, 0, 0), Padding = new Thickness(12, 3, 12, 3), HorizontalAlignment = HorizontalAlignment.Left };
            Panel = new StackPanel { Margin = new Thickness(14, 12, 14, 14) };
            Panel.Children.Add(Title);
            Panel.Children.Add(Check);
            Panel.Children.Add(Text);
            Panel.Children.Add(Button);
            Root = new Border { Background = new SolidColorBrush(colors.CardBg), Child = Panel, Tag = Tag };
        }

        public Border Root { get; }

        public StackPanel Panel { get; }

        public TextBlock Title { get; }

        public CheckBox Check { get; }

        public TextBox Text { get; }

        public Button Button { get; }
    }

    /// The picture of a card: a second copy of its controls drawn off the screen.
    private sealed class LiveSamplePicture(string title) : IBoardUiPicture
    {
        public ImageSource? Render(Size size, double scale) => BoardUiLayer.Snapshot(new LiveSample(title).Root, size, scale);
    }
}
