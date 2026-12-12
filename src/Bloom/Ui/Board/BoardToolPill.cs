using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Core;
using Bloom.Search;
using Microsoft.Win32;

namespace Bloom.Ui.Board;

/// Bottom floating A-style tool pill with contextual mini-strip (stroke color/width, shape kind, stamp kind, sticky color),
/// + 카드 creation popup menu, and bottom-right floating zoom pill.
internal sealed class BoardToolPill : Grid, IStyled, IDisposable
{
    private const double PillHeight = 44;

    /// The pills' distance from the board's bottom edge.
    private const double BottomMargin = 14;

    /// The band along the board's bottom edge the pills take, with a gap above them: what floats over the board (the
    /// work card, the chat) stays above it.
    internal const double BottomReserve = BottomMargin + PillHeight + 12;
    private const double ToolButtonSize = 32;
    private const double ZoomPillHeight = 36;

    private static readonly string[] StrokeColors = ["#E5484D", "#F5A524", "#17C964", "#2F72D6", "#9B6BFF", "#7C7C88"];
    private static readonly double[] StrokeWidths = [2.0, 4.0, 8.0];

    private readonly BoardUiState state;
    private readonly Action onFitView;
    private readonly Func<Size> getViewportSize;

    private readonly SmoothBorder contextStrip;
    private readonly StackPanel contextRow = new() { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
    private readonly SmoothBorder mainPill;
    private readonly SmoothBorder addCardButton;
    private readonly TextBlock addCardLabel;
    private readonly SmoothBorder chatButton;
    private readonly TextBlock chatGlyph;
    private readonly TextBlock chatLabel;
    private readonly SmoothBorder zoomPill;
    private readonly TextBlock zoomLabel;
    private readonly PopupMenu addCardMenu = new();
    private readonly PickerMenu labResults = new(BoardLabResults.ListWidth);

    private readonly Dictionary<BoardTool, (SmoothBorder Button, System.Windows.Shapes.Path Icon)> toolButtons = new();
    private BoardTool lastShapeTool = BoardTool.Rect;
    private bool disposed;

    public BoardToolPill(BoardUiState state, Action onFitView, Func<Size> getViewportSize)
    {
        ArgumentNullException.ThrowIfNull(state);
        ArgumentNullException.ThrowIfNull(onFitView);
        ArgumentNullException.ThrowIfNull(getViewportSize);
        this.state = state;
        this.onFitView = onFitView;
        this.getViewportSize = getViewportSize;

        // Pass clicks through empty areas to the board surface beneath
        Background = null;

        // Bottom-center stack: contextual strip above main floating pill
        var centerStack = new StackPanel
        {
            Orientation = Orientation.Vertical,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, 0, BottomMargin),
        };

        contextStrip = new SmoothBorder
        {
            Role = () => Radii.Control(11, 34),
            Height = 34,
            Padding = new Thickness(8, 0, 8, 0),
            Margin = new Thickness(0, 0, 0, 8),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Center,
            Visibility = Visibility.Collapsed,
            Child = contextRow,
        };
        centerStack.Children.Add(contextStrip);

        var toolsRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };

        // Navigation
        toolsRow.Children.Add(MakeToolButton(BoardTool.Select, Tr("선택 (V)", "Select (V)"),
            "M 4,2.5 L 4,14.5 L 7.6,11.2 L 10.2,15.5 L 12,14.5 L 9.4,10.2 L 13.8,10.2 Z", filled: true));
        toolsRow.Children.Add(MakeToolButton(BoardTool.Hand, Tr("손 이동 (H)", "Hand pan (H)"),
            "M 6,8.5 V 4.5 A 1,1 0 0 1 8,4.5 V 8 M 8,8 V 3.5 A 1,1 0 0 1 10,3.5 V 8 M 10,8 V 4.5 A 1,1 0 0 1 12,4.5 V 9 M 12,9 V 6.5 A 1,1 0 0 1 14,6.5 V 11.5 C 14,14 12,15.5 9.5,15.5 C 7,15.5 5.5,14 4.5,12 L 3,9.5 A 1,1 0 0 1 4.7,8.5 L 6,10.2 Z", filled: false));
        toolsRow.Children.Add(MakePillDivider());

        // Markup
        toolsRow.Children.Add(MakeToolButton(BoardTool.Pen, Tr("펜 (P)", "Pen (P)"),
            "M 12.8,3.2 L 14.8,5.2 L 6.2,13.8 L 3,15 L 4.2,11.8 Z", filled: false));
        toolsRow.Children.Add(MakeToolButton(BoardTool.Highlighter, Tr("형광펜 (M)", "Highlighter (M)"),
            "M 9.5,3 L 14.5,8 L 8,14.5 L 3.5,14.5 L 3.5,10.5 Z M 2.5,15.5 L 14.5,15.5", filled: false));
        toolsRow.Children.Add(MakeShapeButton());
        toolsRow.Children.Add(MakeToolButton(BoardTool.Eraser, Tr("지우개 (E)", "Eraser (E)"),
            "M 10,3.5 L 15,8.5 L 9,14.5 L 5,14.5 L 2.5,12 L 10,3.5 Z M 7.5,14.5 L 14.5,14.5", filled: false));
        toolsRow.Children.Add(MakeToolButton(BoardTool.Laser, Tr("레이저 포인터 (L)", "Laser pointer (L)"),
            "M 3,14 L 11,6 M 11,2.5 V 4.5 M 14.5,6 H 12.5 M 13.5,3.5 L 12.2,4.8 M 8.5,3.5 L 9.8,4.8 M 13.5,8.5 L 12.2,7.2", filled: false));
        toolsRow.Children.Add(MakePillDivider());

        // Notes & Review
        toolsRow.Children.Add(MakeToolButton(BoardTool.Sticky, Tr("포스트잇 (S)", "Sticky note (S)"),
            "M 3,3 H 15 V 11.5 L 11.5,15 H 3 Z M 11.5,15 V 11.5 H 15", filled: false));
        toolsRow.Children.Add(MakeToolButton(BoardTool.Stamp, Tr("스탬프", "Stamp"),
            "M 3.5,13.5 H 14.5 M 4.5,11.5 H 13.5 C 13.5,9.8 11.8,9 10.5,9 V 7 C 11.5,6.2 11.5,3.5 9,3.5 C 6.5,3.5 6.5,6.2 7.5,7 V 9 C 6.2,9 4.5,9.8 4.5,11.5 Z", filled: false));
        toolsRow.Children.Add(MakeToolButton(BoardTool.PinComment, Tr("핀 코멘트 (C)", "Pin comment (C)"),
            "M 3.5,4 H 14.5 V 12 H 7.5 L 4,15 V 12 H 3.5 Z", filled: false));
        toolsRow.Children.Add(MakePillDivider());

        // + 카드 menu button
        addCardLabel = Theme.Label(Tr("+ 카드", "+ Card"), 12.5, Theme.P.Text, Theme.Semi, inBorder: true);
        addCardButton = new SmoothBorder
        {
            Role = () => Radii.Control(9, ToolButtonSize),
            Height = ToolButtonSize,
            Padding = new Thickness(12, 0, 12, 0),
            Margin = new Thickness(2, 0, 2, 0),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Tr("새 카드 추가", "Add new card"),
            Child = addCardLabel,
        };
        addCardButton.MouseEnter += (_, _) => PaintAddCard(hover: true);
        addCardButton.MouseLeave += (_, _) => PaintAddCard(hover: false);
        addCardButton.MouseLeftButtonUp += (_, e) =>
        {
            OpenAddCardMenu();
            e.Handled = true;
        };
        toolsRow.Children.Add(addCardButton);

        // the chat window's toggle, last
        toolsRow.Children.Add(MakePillDivider());
        chatGlyph = Theme.Glyph(G.Chat, 13, Theme.P.TextDim);
        chatGlyph.Margin = new Thickness(0, 0, 6, 0);
        chatLabel = Theme.Label(Tr("채팅", "Chat"), 12.5, Theme.P.Text, Theme.Semi, inBorder: true);
        var chatRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        chatRow.Children.Add(chatGlyph);
        chatRow.Children.Add(chatLabel);
        chatButton = new SmoothBorder
        {
            Role = () => Radii.Control(9, ToolButtonSize),
            Height = ToolButtonSize,
            Padding = new Thickness(10, 0, 12, 0),
            Margin = new Thickness(2, 0, 2, 0),
            BorderThickness = new Thickness(1),
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Tr("채팅 패널 열기", "Toggle chat panel"),
            Child = chatRow,
        };
        chatButton.MouseEnter += (_, _) => PaintChat(hover: true);
        chatButton.MouseLeave += (_, _) => PaintChat(hover: false);
        chatButton.MouseLeftButtonUp += (_, e) =>
        {
            state.SetChatOpen(!state.ChatOpen);
            e.Handled = true;
        };
        toolsRow.Children.Add(chatButton);

        mainPill = new SmoothBorder
        {
            Role = () => Radii.Control(14, PillHeight),
            Height = PillHeight,
            Padding = new Thickness(6, 0, 6, 0),
            BorderThickness = new Thickness(1),
            Child = toolsRow,
        };
        centerStack.Children.Add(mainPill);
        Children.Add(centerStack);

        // Bottom-right floating zoom pill
        var zoomRow = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        zoomRow.Children.Add(MakeZoomIcon(G.Minus, Tr("축소", "Zoom out"), () => StepZoom(1 / 1.25)));

        zoomLabel = Theme.Label("100%", 12, Theme.P.Text, Theme.Medium, inBorder: true);
        var zoomReset = new SmoothBorder
        {
            Role = () => Radii.Control(6, 26),
            Height = 26,
            MinWidth = 46,
            Padding = new Thickness(6, 0, 6, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = Tr("100%로 초기화 (Ctrl+0)", "Reset zoom to 100% (Ctrl+0)"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = zoomLabel,
        };
        zoomReset.MouseEnter += (_, _) => zoomReset.Background = Theme.P.Hover;
        zoomReset.MouseLeave += (_, _) => zoomReset.Background = Brushes.Transparent;
        zoomReset.MouseLeftButtonUp += (_, e) =>
        {
            Size s = getViewportSize();
            state.Viewport.ZoomAt(new Point(s.Width * 0.5, s.Height * 0.5), 1.0);
            state.NotifyViewportChanged();
            e.Handled = true;
        };
        zoomRow.Children.Add(zoomReset);

        zoomRow.Children.Add(MakeZoomIcon(G.Add, Tr("확대", "Zoom in"), () => StepZoom(1.25)));
        zoomRow.Children.Add(new SmoothBorder
        {
            Width = 1,
            Height = 14,
            Background = Theme.P.Line,
            Margin = new Thickness(4, 0, 4, 0),
            VerticalAlignment = VerticalAlignment.Center,
        });

        var fitLabel = Theme.Label(Tr("맞춤", "Fit"), 11.5, Theme.P.TextDim, Theme.Medium, inBorder: true);
        var fitButton = new SmoothBorder
        {
            Role = () => Radii.Control(6, 26),
            Height = 26,
            Padding = new Thickness(7, 0, 7, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = Tr("전체 맞춤 (Ctrl+1)", "Fit all content (Ctrl+1)"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = fitLabel,
        };
        fitButton.MouseEnter += (_, _) =>
        {
            fitButton.Background = Theme.P.Hover;
            fitLabel.Foreground = Theme.P.Text;
        };
        fitButton.MouseLeave += (_, _) =>
        {
            fitButton.Background = Brushes.Transparent;
            fitLabel.Foreground = Theme.P.TextDim;
        };
        fitButton.MouseLeftButtonUp += (_, e) =>
        {
            onFitView();
            e.Handled = true;
        };
        zoomRow.Children.Add(fitButton);

        zoomPill = new SmoothBorder
        {
            Role = () => Radii.Control(12, ZoomPillHeight),
            Height = ZoomPillHeight,
            Padding = new Thickness(6, 0, 6, 0),
            BorderThickness = new Thickness(1),
            HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Bottom,
            Margin = new Thickness(0, 0, BottomMargin, BottomMargin),
            Child = zoomRow,
        };
        Children.Add(zoomPill);

        state.ToolChanged += SyncToolState;
        state.ViewportChanged += SyncZoomLabel;
        state.UiModeChanged += OnUiModeChanged;

        Restyle();
    }

    private void OnUiModeChanged() => PaintChat(chatButton.IsMouseOver);

    /// Raised while the chat window is open, as the header's toggles are.
    private void PaintChat(bool hover)
    {
        bool open = state.ChatOpen;
        chatButton.Background = open
            ? hover ? (UiStyle.Dew ? Theme.P.Dew.CtlHover : Theme.P.BtnHover) : (UiStyle.Dew ? Theme.P.Dew.Ctl : Theme.P.Selected)
            : hover ? Theme.P.Hover : Brushes.Transparent;
        chatButton.BorderBrush = open ? (Theme.P.Dark ? Theme.P.CardLine : Theme.P.BtnEdge) : Brushes.Transparent;
        chatButton.TopLine = open && Theme.P.Dark ? Theme.P.Hilite : null;
        chatGlyph.Foreground = open ? Theme.P.Text : Theme.P.TextDim;
        chatLabel.Foreground = open ? Theme.P.Text : Theme.P.TextDim;
    }

    public bool HandleKey(Key key) => (addCardMenu.IsOpen && addCardMenu.HandleKey(key)) || (labResults.IsOpen && labResults.HandleKey(key));

    public void Restyle()
    {
        PaintPillSurface(mainPill);
        PaintPillSurface(zoomPill);
        PaintPillSurface(contextStrip);
        PaintAddCard(hover: false);
        PaintChat(hover: false);
        SyncToolState();
        SyncZoomLabel();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        addCardMenu.Close();
        labResults.Close();
        state.ToolChanged -= SyncToolState;
        state.ViewportChanged -= SyncZoomLabel;
        state.UiModeChanged -= OnUiModeChanged;
    }

    private void PaintPillSurface(SmoothBorder pill)
    {
        MenuCard.Paint(pill);
        if (UiStyle.Dew) pill.LiftDew(DewLook.For(Theme.P.Dark).Capsule);
        else pill.Lift(16, 4, Theme.P.Dark ? 0.35 : 0.14);
    }

    private void PaintAddCard(bool hover)
    {
        addCardButton.Background = hover
            ? (UiStyle.Dew ? Theme.P.Dew.CtlHover : Theme.P.BtnHover)
            : (UiStyle.Dew ? Theme.P.Dew.Ctl : Theme.P.Btn);
        addCardButton.BorderBrush = Theme.P.Dark ? Theme.P.CardLine : Theme.P.BtnEdge;
        addCardButton.TopLine = Theme.P.Dark ? Theme.P.Hilite : null;
        addCardLabel.Foreground = Theme.P.Text;
    }

    private SmoothBorder MakeToolButton(BoardTool tool, string tip, string geometry, bool filled)
    {
        var icon = MakeVectorIcon(geometry, filled);
        var b = new SmoothBorder
        {
            Role = () => Radii.Control(9, ToolButtonSize),
            Width = ToolButtonSize,
            Height = ToolButtonSize,
            Margin = new Thickness(1, 0, 1, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = tip,
            VerticalAlignment = VerticalAlignment.Center,
            Child = icon,
        };
        b.MouseEnter += (_, _) =>
        {
            if (state.Tool != tool) b.Background = Theme.P.Hover;
        };
        b.MouseLeave += (_, _) =>
        {
            if (state.Tool != tool) b.Background = Brushes.Transparent;
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            state.SetTool(tool);
            e.Handled = true;
        };
        toolButtons[tool] = (b, icon);
        return b;
    }

    private SmoothBorder MakeShapeButton()
    {
        var icon = MakeVectorIcon("M 3,4.5 H 10.5 V 12 H 3 Z M 11.5,9.5 A 3.5,3.5 0 1 1 11.49,9.5 Z", filled: false);
        var b = new SmoothBorder
        {
            Role = () => Radii.Control(9, ToolButtonSize),
            Width = ToolButtonSize,
            Height = ToolButtonSize,
            Margin = new Thickness(1, 0, 1, 0),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = Tr("도형 (사각형, 원, 화살표, 선)", "Shape (Rect · Ellipse · Arrow · Line)"),
            VerticalAlignment = VerticalAlignment.Center,
            Child = icon,
        };
        b.MouseEnter += (_, _) =>
        {
            if (!IsShapeTool(state.Tool)) b.Background = Theme.P.Hover;
        };
        b.MouseLeave += (_, _) =>
        {
            if (!IsShapeTool(state.Tool)) b.Background = Brushes.Transparent;
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            state.SetTool(lastShapeTool);
            e.Handled = true;
        };
        toolButtons[BoardTool.Rect] = (b, icon);
        return b;
    }

    private static System.Windows.Shapes.Path MakeVectorIcon(string pathData, bool filled)
    {
        var geo = Geometry.Parse(pathData);
        geo.Freeze();
        return new System.Windows.Shapes.Path
        {
            Data = geo,
            Width = 15,
            Height = 15,
            Stretch = Stretch.Uniform,
            StrokeThickness = filled ? 0 : 1.45,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            Tag = filled,
        };
    }

    private static bool IsShapeTool(BoardTool tool) => tool is BoardTool.Rect or BoardTool.Ellipse or BoardTool.Arrow or BoardTool.Line;

    private void SyncToolState()
    {
        if (IsShapeTool(state.Tool)) lastShapeTool = state.Tool;

        foreach (var (tool, (button, icon)) in toolButtons)
        {
            bool active = tool == BoardTool.Rect ? IsShapeTool(state.Tool) : state.Tool == tool;
            bool filled = icon.Tag is true;
            button.Background = active ? Theme.P.Accent : Brushes.Transparent;
            Brush ink = active ? Theme.P.AccentInk : Theme.P.TextDim;
            icon.Fill = filled ? ink : null;
            icon.Stroke = filled ? null : ink;
        }

        RebuildContextStrip();
    }

    private void RebuildContextStrip()
    {
        contextRow.Children.Clear();

        switch (state.Tool)
        {
            case BoardTool.Pen:
            case BoardTool.Highlighter:
                AddStrokeColorSwatches();
                contextRow.Children.Add(MakeStripDivider());
                AddStrokeWidthDots();
                contextStrip.Visibility = Visibility.Visible;
                break;

            case BoardTool.Rect:
            case BoardTool.Ellipse:
            case BoardTool.Arrow:
            case BoardTool.Line:
                AddShapeSwitchers();
                contextRow.Children.Add(MakeStripDivider());
                AddStrokeColorSwatches();
                contextStrip.Visibility = Visibility.Visible;
                break;

            case BoardTool.Stamp:
                AddStampSwitchers();
                contextStrip.Visibility = Visibility.Visible;
                break;

            case BoardTool.Sticky:
                AddStickyColorSwatches();
                contextStrip.Visibility = Visibility.Visible;
                break;

            default:
                contextStrip.Visibility = Visibility.Collapsed;
                break;
        }
    }

    private void AddStrokeColorSwatches()
    {
        foreach (string hex in StrokeColors)
        {
            string chosen = hex;
            bool active = string.Equals(state.ActiveStrokeColorHex, hex, StringComparison.OrdinalIgnoreCase);
            var dot = new SmoothBorder
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(2, 0, 2, 0),
                Background = ParseBrush(hex),
                BorderBrush = active ? Theme.P.Text : Theme.P.CardLine,
                BorderThickness = new Thickness(active ? 2 : 1),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = hex,
            };
            dot.MouseLeftButtonUp += (_, e) =>
            {
                state.ActiveStrokeColorHex = chosen;
                RebuildContextStrip();
                e.Handled = true;
            };
            contextRow.Children.Add(dot);
        }
    }

    private void AddStrokeWidthDots()
    {
        foreach (double w in StrokeWidths)
        {
            double widthVal = w;
            bool active = Math.Abs(state.ActiveStrokeWidth - w) < 0.5;
            double dotSize = w <= 2.5 ? 5 : w <= 5 ? 8 : 11;
            var circle = new System.Windows.Shapes.Ellipse
            {
                Width = dotSize,
                Height = dotSize,
                Fill = active ? Theme.P.AccentInk : Theme.P.Text,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var b = new SmoothBorder
            {
                Width = 24,
                Height = 24,
                CornerRadius = new CornerRadius(12),
                Margin = new Thickness(1, 0, 1, 0),
                Background = active ? Theme.P.Accent : Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = string.Format(CultureInfo.InvariantCulture, "{0:0}px", w),
                Child = circle,
            };
            b.MouseLeftButtonUp += (_, e) =>
            {
                state.ActiveStrokeWidth = widthVal;
                RebuildContextStrip();
                e.Handled = true;
            };
            contextRow.Children.Add(b);
        }
    }

    private void AddShapeSwitchers()
    {
        (BoardTool Tool, string Label)[] shapes =
        [
            (BoardTool.Rect, Tr("사각형", "Rect")),
            (BoardTool.Ellipse, Tr("원", "Ellipse")),
            (BoardTool.Arrow, Tr("화살표", "Arrow")),
            (BoardTool.Line, Tr("선", "Line")),
        ];
        foreach (var (tool, label) in shapes)
        {
            BoardTool t = tool;
            bool active = state.Tool == t;
            var chip = new SmoothBorder
            {
                Role = () => Radii.Control(7, 24),
                Height = 24,
                Padding = new Thickness(8, 0, 8, 0),
                Margin = new Thickness(1, 0, 1, 0),
                Background = active ? Theme.P.Accent : Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = Theme.Label(label, 11.5, active ? Theme.P.AccentInk : Theme.P.TextDim, Theme.Medium, inBorder: true),
            };
            chip.MouseLeftButtonUp += (_, e) =>
            {
                state.SetTool(t);
                e.Handled = true;
            };
            contextRow.Children.Add(chip);
        }
    }

    private void AddStampSwitchers()
    {
        (string Kind, string Label)[] choices =
        [
            ("approve", Tr("승인", "Approve")),
            ("revise", Tr("수정", "Revise")),
            ("question", Tr("질문", "Question")),
            ("good", Tr("좋음", "Good")),
            ("star", Tr("중요", "Important")),
            ("check", Tr("확인", "Check")),
            ("idea", Tr("아이디어", "Idea")),
            ("hold", Tr("보류", "On hold")),
        ];
        foreach (var (kind, label) in choices)
        {
            string k = kind;
            bool active = string.Equals(state.ActiveStampKind, k, StringComparison.OrdinalIgnoreCase);
            var chip = new SmoothBorder
            {
                Role = () => Radii.Control(7, 24),
                Height = 24,
                Padding = new Thickness(9, 0, 9, 0),
                Margin = new Thickness(1, 0, 1, 0),
                Background = active ? Theme.P.Accent : Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                Child = Theme.Label(label, 11.5, active ? Theme.P.AccentInk : Theme.P.TextDim, Theme.Medium, inBorder: true),
            };
            chip.MouseLeftButtonUp += (_, e) =>
            {
                state.ActiveStampKind = k;
                RebuildContextStrip();
                e.Handled = true;
            };
            contextRow.Children.Add(chip);
        }
    }

    private void AddStickyColorSwatches()
    {
        (StickyColor Slot, string Hex, string Name)[] slots =
        [
            (StickyColor.Amber, "#E8B949", Tr("앰버", "Amber")),
            (StickyColor.Rose, "#E87A96", Tr("로즈", "Rose")),
            (StickyColor.Mint, "#49C596", Tr("민트", "Mint")),
            (StickyColor.Sky, "#5CA4E8", Tr("스카이", "Sky")),
            (StickyColor.Lavender, "#A78BFA", Tr("라벤더", "Lavender")),
            (StickyColor.Neutral, "#8E8E98", Tr("뉴트럴", "Neutral")),
        ];
        foreach (var (slot, hex, name) in slots)
        {
            StickyColor s = slot;
            bool active = state.ActiveStickyColor == s;
            var dot = new SmoothBorder
            {
                Width = 18,
                Height = 18,
                CornerRadius = new CornerRadius(9),
                Margin = new Thickness(2, 0, 2, 0),
                Background = ParseBrush(hex),
                BorderBrush = active ? Theme.P.Text : Theme.P.CardLine,
                BorderThickness = new Thickness(active ? 2 : 1),
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = name,
            };
            dot.MouseLeftButtonUp += (_, e) =>
            {
                state.ActiveStickyColor = s;
                RebuildContextStrip();
                e.Handled = true;
            };
            contextRow.Children.Add(dot);
        }
    }

    private void OpenAddCardMenu()
    {
        var items = new List<ActionItem>
        {
            new() { Glyph = G.Palette, Title = Tr("컬러 토큰", "Color token"), Run = AddColorTokenCard },
            new() { Glyph = G.Pen, Title = Tr("타이포 견본", "Type specimen"), Run = AddTypoCard },
            new() { Glyph = G.Document, Title = Tr("마크다운", "Markdown"), Run = AddMarkdownCard },
            new() { Glyph = G.Screen, Title = Tr("비교", "Compare"), Run = AddCompareCard },
            new() { Glyph = G.Tab, Title = Tr("프레임", "Frame"), Run = AddFrame },
            new() { Title = "" },
            new() { Glyph = G.Camera, Title = Tr("이미지 파일 추가", "Add image file"), Run = AddImageFiles },
            new() { Glyph = G.Palette, Title = BoardLabResults.Title, Run = OpenLabResults },
        };
        addCardMenu.Open(items, addCardButton);
    }

    /// The finished lab sessions over the + 카드 button; the one picked goes to the middle of the view.
    private void OpenLabResults() => labResults.Open(BoardLabResults.Items(state, ViewportCenterWorld), addCardButton, above: true);

    private Point ViewportCenterWorld()
    {
        Size view = getViewportSize();
        return state.Viewport.ScreenToWorld(new Point(view.Width * 0.5, view.Height * 0.5));
    }

    private void AddColorTokenCard()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Color seed = Theme.P.Accent.Color;
        TonalScale scale = TonalScale.FromSeed(seed);
        var item = BoardItem.Create(BoardItemKind.ColorToken, now);
        Point center = ViewportCenterWorld();
        item.W = 340;
        item.H = 160;
        item.X = center.X - (item.W * 0.5);
        item.Y = center.Y - (item.H * 0.5);
        item.Z = state.NextZ();
        item.ColorToken!.SourceMode = ColorSourceMode.Seed;
        item.ColorToken.SeedHex = $"#{seed.R:X2}{seed.G:X2}{seed.B:X2}";
        item.ColorToken.PaletteHex = scale.Stops.Select(s => $"#{s.Color.R:X2}{s.Color.G:X2}{s.Color.B:X2}").ToList();
        item.ColorToken.SelectedPair = new BoardColorPair
        {
            FgHex = item.ColorToken.PaletteHex[1],
            BgHex = item.ColorToken.PaletteHex[7],
        };

        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        state.SetSelection([item.Id], item.Id);
    }

    private void AddTypoCard()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var item = BoardItem.Create(BoardItemKind.Typo, now);
        Point center = ViewportCenterWorld();
        item.W = 340;
        item.H = 150;
        item.X = center.X - (item.W * 0.5);
        item.Y = center.Y - (item.H * 0.5);
        item.Z = state.NextZ();
        item.Typo!.FontFamily = "Segoe UI";
        item.Typo.SampleText = Tr("가나다 ABC 123", "The quick brown fox 123");
        item.Typo.FontSize = 30;
        item.Typo.LineHeight = 1.4;

        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        state.SetSelection([item.Id], item.Id);
    }

    private void AddMarkdownCard()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var item = BoardItem.Create(BoardItemKind.Markdown, now);
        Point center = ViewportCenterWorld();
        item.W = 340;
        item.H = 220;
        item.X = center.X - (item.W * 0.5);
        item.Y = center.Y - (item.H * 0.5);
        item.Z = state.NextZ();
        item.Markdown!.Title = Tr("새 노트", "New note");
        item.Markdown.Text = Tr("- 메모 내용", "- Write notes here.");

        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        state.SetSelection([item.Id], item.Id);
        state.RequestEditItem(item.Id);
    }

    private void AddCompareCard()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        var item = BoardItem.Create(BoardItemKind.Compare, now);
        Point center = ViewportCenterWorld();
        item.W = 420;
        item.H = 280;
        item.X = center.X - (item.W * 0.5);
        item.Y = center.Y - (item.H * 0.5);
        item.Z = state.NextZ();
        item.Compare!.Mode = CompareMode.Split;
        item.Compare.SplitRatio = 0.5;

        state.ApplyOps([state.Session.Ops.UpsertItem(item, BoardOpFactory.NewBatchId())]);
        state.SetSelection([item.Id], item.Id);
    }

    private void AddFrame()
    {
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Point center = ViewportCenterWorld();
        var frame = new BoardFrame
        {
            Id = BoardOpFactory.NewId(),
            Title = Tr("새 프레임", "New frame"),
            W = 680,
            H = 440,
            X = center.X - 340,
            Y = center.Y - 220,
            CreatedAt = now,
        };
        state.ApplyOps([state.Session.Ops.UpsertFrame(frame, BoardOpFactory.NewBatchId())]);
        state.SelectFrame(frame.Id);
    }

    private void AddImageFiles()
    {
        var dialog = new OpenFileDialog
        {
            Title = Tr("이미지 파일 추가", "Add image file"),
            Filter = Tr("이미지 파일|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|모든 파일|*.*", "Image files|*.png;*.jpg;*.jpeg;*.webp;*.gif;*.bmp|All files|*.*"),
            Multiselect = true,
        };
        if (dialog.ShowDialog() != true || dialog.FileNames.Length == 0) return;

        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        Point center = ViewportCenterWorld();
        string batch = BoardOpFactory.NewBatchId();
        var ops = new List<BoardOp>();
        var ids = new List<string>();
        double offsetX = 0;

        foreach (string path in dialog.FileNames)
        {
            try
            {
                string ext = BoardAssets.NormalizeExtension(Path.GetExtension(path));
                string sha = BoardAssets.CopyIn(state.BoardDir, path, ext, out _);
                (int w, int h) = ReadImageDimensions(path);
                double scale = Math.Max(w, h) > 480 ? 480.0 / Math.Max(w, h) : 1.0;
                double cardW = Math.Max(140, Math.Round(w * scale));
                double cardH = Math.Max(100, Math.Round(h * scale));

                var item = BoardItem.Create(BoardItemKind.Image, now);
                item.W = cardW;
                item.H = cardH;
                item.X = center.X - (cardW * 0.5) + offsetX;
                item.Y = center.Y - (cardH * 0.5);
                item.Z = state.NextZ() + ops.Count;
                item.Image!.AssetHash = sha;
                item.Image.Extension = ext;
                item.Image.OriginalWidth = w;
                item.Image.OriginalHeight = h;
                item.Image.PaletteHex = BoardImagePalette.Of(BoardAssets.AssetPath(state.BoardDir, sha, ext));

                ops.Add(state.Session.Ops.UpsertItem(item, batch));
                ids.Add(item.Id);
                offsetX += cardW + 24;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or BoardFileTooLargeException)
            {
                Log.Error("board add image", e);
            }
        }

        if (ops.Count > 0)
        {
            state.ApplyOps(ops);
            state.SetSelection(ids, ids[^1]);
        }
    }

    private static (int Width, int Height) ReadImageDimensions(string path)
    {
        try
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
            if (decoder.Frames.Count > 0 && decoder.Frames[0].PixelWidth > 0 && decoder.Frames[0].PixelHeight > 0)
                return (decoder.Frames[0].PixelWidth, decoder.Frames[0].PixelHeight);
        }
        catch (Exception e) when (e is IOException or NotSupportedException or InvalidOperationException)
        {
            Log.Error("board image size", e);
        }

        return (360, 240);
    }

    private void StepZoom(double factor)
    {
        Size view = getViewportSize();
        state.Viewport.ZoomAt(new Point(view.Width * 0.5, view.Height * 0.5), state.Viewport.Zoom * factor);
        state.NotifyViewportChanged();
    }

    private void SyncZoomLabel()
    {
        int pct = (int)Math.Round(state.Viewport.Zoom * 100);
        zoomLabel.Text = pct.ToString(CultureInfo.InvariantCulture) + "%";
    }

    private static SmoothBorder MakeZoomIcon(char glyph, string tip, Action click)
    {
        var b = new SmoothBorder
        {
            Role = () => Radii.Control(6, 26),
            Width = 26,
            Height = 26,
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            ToolTip = tip,
            VerticalAlignment = VerticalAlignment.Center,
            Child = Theme.Glyph(glyph, 11, Theme.P.TextDim),
        };
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    private static SmoothBorder MakePillDivider() => new()
    {
        Width = 1,
        Height = 20,
        Background = Theme.P.Line,
        Margin = new Thickness(5, 0, 5, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static SmoothBorder MakeStripDivider() => new()
    {
        Width = 1,
        Height = 16,
        Background = Theme.P.Line,
        Margin = new Thickness(6, 0, 6, 0),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private static SolidColorBrush ParseBrush(string hex)
    {
        Color c = Color.FromRgb(0xE5, 0x48, 0x4D);
        if (hex.Length == 7 && hex[0] == '#' && uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
            c = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        var b = new SolidColorBrush(c);
        b.Freeze();
        return b;
    }
}
