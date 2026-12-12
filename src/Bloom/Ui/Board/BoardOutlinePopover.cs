using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Board.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// Floating outline popover anchored below the [목차] header button.
/// Lists Overview document, frames with nested cards, unassigned cards, and AI tasks with live status dots.
internal sealed class BoardOutlinePopover : SmoothBorder, IStyled, IDisposable
{
    private const double PopoverWidth = 276;
    private const double PopoverMaxHeight = 520;

    private readonly BoardUiState state;
    private readonly StackPanel list = new();
    private bool disposed;

    public BoardOutlinePopover(BoardUiState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;

        Width = PopoverWidth;
        MaxHeight = PopoverMaxHeight;
        HorizontalAlignment = HorizontalAlignment.Left;
        VerticalAlignment = VerticalAlignment.Top;
        Margin = new Thickness(12, 8, 0, 0);
        BorderThickness = new Thickness(1);
        Role = () => Radii.Menu(12);
        Visibility = Visibility.Collapsed;

        var layout = new Grid();
        layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1) });
        layout.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });

        var head = new DockPanel { Margin = new Thickness(12, 9, 8, 9) };
        var closeBtn = ToolUi.Button(G.Close, Tr("닫기", "Close"), () => state.SetOutlineOpen(false));
        DockPanel.SetDock(closeBtn, Dock.Right);
        head.Children.Add(closeBtn);
        head.Children.Add(Theme.T(Tr("목차", "Outline"), 12.5, Theme.P.Text, Theme.Semi));
        layout.Children.Add(head);

        var line = new SmoothBorder { Height = 1, Background = Theme.P.Line };
        Grid.SetRow(line, 1);
        layout.Children.Add(line);

        list.Margin = new Thickness(6, 6, 6, 8);
        var scroll = ToolUi.Scroll(list);
        Grid.SetRow(scroll, 2);
        layout.Children.Add(scroll);

        Child = layout;

        state.SnapshotChanged += OnStateChanged;
        state.UiModeChanged += OnUiModeChanged;
        state.SelectionChanged += OnStateChanged;

        Restyle();
    }

    public override void Restyle()
    {
        base.Restyle();
        MenuCard.Paint(this);
        if (UiStyle.Dew) LiftDew(DewLook.For(Theme.P.Dark).Menu);
        else LiftMenu();
        if (state.OutlineOpen) Rebuild();
    }

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        state.SnapshotChanged -= OnStateChanged;
        state.UiModeChanged -= OnUiModeChanged;
        state.SelectionChanged -= OnStateChanged;
    }

    private void OnUiModeChanged()
    {
        Visibility = state.OutlineOpen ? Visibility.Visible : Visibility.Collapsed;
        if (state.OutlineOpen) Rebuild();
    }

    private void OnStateChanged()
    {
        if (state.OutlineOpen) Rebuild();
    }

    private void Rebuild()
    {
        list.Children.Clear();
        BoardDoc doc = state.Doc;

        // 1. Overview document
        list.Children.Add(MakeRow(
            Theme.Glyph(G.Document, 12.5, Theme.P.Accent),
            Tr("개요 문서", "Overview document"),
            null,
            indent: 0,
            selected: false,
            () =>
            {
                state.SetOutlineOpen(false);
                state.RequestOpenInDocView("");
            }));

        List<BoardItem> liveItems = doc.Items.Where(i => i.DeletedAt is null).ToList();
        List<BoardItem> aiTasks = liveItems.Where(i => i.Kind == BoardItemKind.AiTask).ToList();
        List<BoardItem> regularItems = liveItems.Where(i => i.Kind != BoardItemKind.AiTask).ToList();

        // 2. Frames + nested cards
        if (doc.Frames.Count > 0)
        {
            list.Children.Add(MakeSectionHeader(Tr("프레임", "Frames"), doc.Frames.Count));
            foreach (var frame in doc.Frames)
            {
                string frameId = frame.Id;
                List<BoardItem> children = regularItems.Where(i => string.Equals(i.FrameId, frameId, StringComparison.Ordinal)).ToList();
                string frameTitle = string.IsNullOrWhiteSpace(frame.Title) ? Tr("이름 없는 프레임", "Untitled frame") : frame.Title;

                FrameworkElement frameLead = string.IsNullOrWhiteSpace(frame.ColorTag)
                    ? Theme.Glyph(G.Tab, 12, Theme.P.TextDim)
                    : MakeDot(ParseColorOrDefault(frame.ColorTag, Theme.P.Accent.Color));

                list.Children.Add(MakeRow(
                    frameLead,
                    frameTitle,
                    children.Count > 0 ? children.Count.ToString(CultureInfo.InvariantCulture) : null,
                    indent: 0,
                    selected: string.Equals(state.SelectedFrameId, frameId, StringComparison.Ordinal),
                    () => FocusFrame(frameId)));

                foreach (var child in children)
                {
                    BoardItem captured = child;
                    list.Children.Add(MakeRow(
                        Theme.Glyph(KindGlyph(captured.Kind), 11, Theme.P.TextFaint),
                        CardLabel(captured),
                        KindBadge(captured.Kind),
                        indent: 14,
                        selected: string.Equals(state.PrimarySelectedId, captured.Id, StringComparison.Ordinal),
                        () => PickItem(captured)));
                }
            }
        }

        // 3. Unassigned cards
        var frameIds = new HashSet<string>(doc.Frames.Select(f => f.Id), StringComparer.Ordinal);
        List<BoardItem> unassigned = regularItems
            .Where(i => string.IsNullOrEmpty(i.FrameId) || !frameIds.Contains(i.FrameId))
            .ToList();
        if (unassigned.Count > 0)
        {
            list.Children.Add(MakeSectionHeader(Tr("카드", "Cards"), unassigned.Count));
            foreach (var item in unassigned)
            {
                BoardItem captured = item;
                list.Children.Add(MakeRow(
                    Theme.Glyph(KindGlyph(captured.Kind), 11.5, Theme.P.TextDim),
                    CardLabel(captured),
                    KindBadge(captured.Kind),
                    indent: 0,
                    selected: string.Equals(state.PrimarySelectedId, captured.Id, StringComparison.Ordinal),
                    () => PickItem(captured)));
            }
        }

        // 4. AI tasks with live status dot
        if (aiTasks.Count > 0)
        {
            list.Children.Add(MakeSectionHeader(Tr("AI 작업", "AI tasks"), aiTasks.Count));
            foreach (var task in aiTasks)
            {
                BoardItem captured = task;
                AiTaskStatus status = captured.AiTask?.Status ?? AiTaskStatus.Running;
                string summary = string.IsNullOrWhiteSpace(captured.AiTask?.Summary)
                    ? Tr("AI 작업", "AI task")
                    : captured.AiTask.Summary;
                list.Children.Add(MakeRow(
                    MakeDot(AiStatusColor(status)),
                    summary,
                    AiStatusLabel(status),
                    indent: 0,
                    selected: string.Equals(state.PrimarySelectedId, captured.Id, StringComparison.Ordinal),
                    () => PickItem(captured)));
            }
        }

        if (doc.Frames.Count == 0 && liveItems.Count == 0)
        {
            var empty = Theme.T(Tr("추가된 카드가 없습니다.", "No cards added yet."), 12, Theme.P.TextFaint, Theme.Regular, false);
            empty.Margin = new Thickness(10, 12, 10, 8);
            list.Children.Add(empty);
        }
    }

    private void FocusFrame(string frameId)
    {
        state.SetOutlineOpen(false);
        if (state.ViewMode != BoardViewMode.Board) state.SetViewMode(BoardViewMode.Board);
        state.SelectFrame(frameId);
        state.RequestFocusItem(frameId);
    }

    private void PickItem(BoardItem item)
    {
        state.SetOutlineOpen(false);
        if (state.ViewMode == BoardViewMode.Document && item.Kind == BoardItemKind.Markdown)
        {
            state.RequestOpenInDocView(item.Id);
            return;
        }

        if (state.ViewMode != BoardViewMode.Board) state.SetViewMode(BoardViewMode.Board);
        state.SetSelection([item.Id], item.Id);
        state.RequestFocusItem(item.Id);
    }

    private static FrameworkElement MakeSectionHeader(string title, int count)
    {
        var row = new DockPanel { Margin = new Thickness(8, 10, 8, 4) };
        var countText = Theme.T(count.ToString(CultureInfo.InvariantCulture), 11, Theme.P.TextFaint, Theme.Medium, false);
        DockPanel.SetDock(countText, Dock.Right);
        row.Children.Add(countText);
        row.Children.Add(Theme.T(title, 11, Theme.P.TextFaint, Theme.Semi, false));
        return row;
    }

    private static SmoothBorder MakeRow(FrameworkElement lead, string title, string? trailing, double indent, bool selected, Action click)
    {
        var grid = new Grid();
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        lead.VerticalAlignment = VerticalAlignment.Center;
        lead.Margin = new Thickness(0, 0, 8, 0);
        grid.Children.Add(lead);

        var titleText = Theme.T(title, 12.5, Theme.P.Text, selected ? Theme.Semi : Theme.Medium);
        titleText.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(titleText, 1);
        grid.Children.Add(titleText);

        if (!string.IsNullOrEmpty(trailing))
        {
            var badge = Theme.T(trailing, 11, Theme.P.TextFaint, Theme.Regular, false);
            badge.Margin = new Thickness(8, 0, 0, 0);
            badge.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(badge, 2);
            grid.Children.Add(badge);
        }

        var row = new SmoothBorder
        {
            Role = () => Radii.Row(7),
            Padding = new Thickness(8 + indent, 6, 8, 6),
            Margin = new Thickness(0, 1, 0, 1),
            Background = selected ? Theme.P.Selected : Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = grid,
        };
        row.MouseEnter += (_, _) =>
        {
            if (!selected) row.Background = Theme.P.Hover;
        };
        row.MouseLeave += (_, _) =>
        {
            if (!selected) row.Background = Brushes.Transparent;
        };
        row.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return row;
    }

    private static Ellipse MakeDot(Color c)
    {
        var b = new SolidColorBrush(c);
        b.Freeze();
        return new Ellipse
        {
            Width = 7,
            Height = 7,
            Fill = b,
            VerticalAlignment = VerticalAlignment.Center,
        };
    }

    private static char KindGlyph(BoardItemKind kind) => kind switch
    {
        BoardItemKind.Image => G.Camera,
        BoardItemKind.ColorToken => G.Palette,
        BoardItemKind.Compare => G.Screen,
        BoardItemKind.Typo => G.Pen,
        BoardItemKind.FilePin => G.Attach,
        BoardItemKind.Markdown => G.Document,
        BoardItemKind.Sticky => G.Page,
        BoardItemKind.AiTask => G.Sparkle,
        BoardItemKind.Ui => G.Sliders,
        _ => G.Page,
    };

    private static string KindBadge(BoardItemKind kind) => kind switch
    {
        BoardItemKind.Image => Tr("이미지", "Image"),
        BoardItemKind.ColorToken => Tr("컬러", "Color"),
        BoardItemKind.Compare => Tr("비교", "Compare"),
        BoardItemKind.Typo => Tr("타이포", "Typo"),
        BoardItemKind.FilePin => Tr("파일", "File"),
        BoardItemKind.Markdown => Tr("문서", "Doc"),
        BoardItemKind.Sticky => Tr("메모", "Sticky"),
        BoardItemKind.Ui => BoardPanelKit.KindLabel(kind),
        _ => "",
    };

    internal static string CardLabel(BoardItem item)
    {
        string raw = item.Kind switch
        {
            BoardItemKind.Markdown => FirstNonEmpty(item.Markdown?.Title, FirstLine(item.Markdown?.Text), Tr("마크다운 카드", "Markdown card")),
            BoardItemKind.Sticky => FirstNonEmpty(FirstLine(item.Sticky?.Text), Tr("포스트잇", "Sticky note")),
            BoardItemKind.ColorToken => FirstNonEmpty(item.ColorToken?.SeedHex, Tr("컬러 토큰", "Color token")),
            BoardItemKind.Typo => FirstNonEmpty(item.Typo?.FontFamily, FirstLine(item.Typo?.SampleText), Tr("타이포 견본", "Type specimen")),
            BoardItemKind.FilePin => FirstNonEmpty(item.FilePin?.FileName, Tr("파일 핀", "File pin")),
            BoardItemKind.Compare => Tr("비교 카드", "Compare card"),
            BoardItemKind.Image => Tr("이미지 카드", "Image card"),
            BoardItemKind.AiTask => FirstNonEmpty(item.AiTask?.Summary, Tr("AI 작업", "AI task")),
            BoardItemKind.Ui => FirstNonEmpty(FirstLine(item.Ui?.Title), BoardPanelKit.KindLabel(item.Kind)),
            _ => Tr("카드", "Card"),
        };
        if (raw.Length <= 42) return raw;
        // not between the halves of a surrogate pair
        return raw[..(char.IsHighSurrogate(raw[41]) ? 41 : 42)] + "…";
    }

    private static string FirstNonEmpty(params string?[] candidates)
    {
        foreach (string? s in candidates)
            if (!string.IsNullOrWhiteSpace(s)) return s.Trim();
        return "";
    }

    private static string? FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return null;
        string trimmed = text.TrimStart('#', '-', '*', ' ', '\t', '\r', '\n');
        int nl = trimmed.IndexOfAny(['\r', '\n']);
        return nl < 0 ? trimmed : trimmed[..nl].Trim();
    }

    private static Color AiStatusColor(AiTaskStatus status) => status switch
    {
        AiTaskStatus.Done => Theme.P.Ok.Color,
        AiTaskStatus.Failed => Theme.P.Danger.Color,
        AiTaskStatus.NeedsApproval or AiTaskStatus.Question => Theme.P.Warn.Color,
        _ => Theme.P.Accent.Color,
    };

    private static string AiStatusLabel(AiTaskStatus status) => status switch
    {
        AiTaskStatus.Running => Tr("진행 중", "Running"),
        AiTaskStatus.NeedsApproval => Tr("승인 대기", "Approval"),
        AiTaskStatus.Question => Tr("질문", "Question"),
        AiTaskStatus.Done => Tr("완료", "Done"),
        AiTaskStatus.Failed => Tr("실패", "Failed"),
        _ => "",
    };

    private static Color ParseColorOrDefault(string? hex, Color fallback)
    {
        if (hex is { Length: 7 } && hex[0] == '#'
            && uint.TryParse(hex.AsSpan(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint v))
            return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return fallback;
    }
}
