using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Bloom.Board.App;
using Bloom.Board.Core;
using Bloom.Board.Design;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The dock's 작업 카드 pane: the inspector of the selected card. With nothing selected it shows the board (its title,
/// its counts, buttons that add a card); with one card, what every card has (압정, 복제, 순서, 삭제) and the controls of
/// its kind; with several, only what they share. Every change goes out as ops through BoardUiState, a drag or a run of
/// typing as one undo step. The colour token's controls are in BoardWorkCardView.Color.cs.
internal sealed partial class BoardWorkCardView : Border, IDisposable
{
    private const double LabelWidth = 62;
    private const int TextCommitMs = 350;
    private const int FlashMs = 2600;
    private const int MaxFontRows = 60;
    private const int MaxMissingShown = 12;
    private const string DefaultTypoFamily = "Malgun Gothic";

    private static IReadOnlyList<string>? fontFamilies;

    private readonly BoardUiState state;
    private readonly StackPanel body = new() { Margin = new Thickness(BoardDockPanel.Inset, 14, BoardDockPanel.Inset, 20) };
    private readonly ScrollViewer scroll;
    private readonly TextBlock flash;
    private readonly DispatcherTimer flashTimer;
    private readonly List<Action> flushers = new();
    private BoardCanvasColors colors = BoardCanvasColors.FromTheme();
    private Action? refreshLive;
    private Popup? fontPopup;
    private string? shownId;
    private int addCount;
    private bool active, stale = true, applying, converting, disposed;

    public BoardWorkCardView(BoardUiState state)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        scroll = new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = Launcher.ThinScroll(),
            Focusable = false,
        };
        flash = BoardDockPanel.Wrapped("", 12, Theme.P.TextDim);
        flash.Margin = new Thickness(BoardDockPanel.Inset, 8, BoardDockPanel.Inset, 10);
        flash.Visibility = Visibility.Collapsed;
        AutomationProperties.SetLiveSetting(flash, AutomationLiveSetting.Polite);
        flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(FlashMs) };
        flashTimer.Tick += OnFlashTick;

        var root = new Grid();
        root.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        root.Children.Add(scroll);
        Grid.SetRow(flash, 1);
        root.Children.Add(flash);
        Child = root;

        state.SelectionChanged += OnSelectionChanged;
        state.SnapshotChanged += OnSnapshotChanged;
        LostKeyboardFocus += OnFocusLeft;
        LostMouseCapture += OnCaptureLeft;
    }

    /// Shown or not: a hidden pane builds nothing and catches up when it is shown again.
    public void SetActive(bool on)
    {
        if (disposed || active == on) return;
        active = on;
        if (on && stale) Rebuild();
        if (!on) Flush();
    }

    /// The theme or the style changed: everything drawn again in it.
    public void Repaint()
    {
        if (disposed) return;
        colors = BoardCanvasColors.FromTheme();
        flash.Foreground = Theme.P.TextDim;
        if (active) Rebuild();
        else stale = true;
    }

    public void Dispose()
    {
        if (disposed) return;
        Flush();
        disposed = true;
        state.SelectionChanged -= OnSelectionChanged;
        state.SnapshotChanged -= OnSnapshotChanged;
        LostKeyboardFocus -= OnFocusLeft;
        LostMouseCapture -= OnCaptureLeft;
        flashTimer.Stop();
        flashTimer.Tick -= OnFlashTick;
        if (fontPopup is not null) fontPopup.IsOpen = false;
        flushers.Clear();
        refreshLive = null;
    }

    // ── following the board ─────────────────────────────────────────────────────────────────────

    private void OnSelectionChanged()
    {
        if (disposed) return;
        if (!active)
        {
            stale = true;
            return;
        }
        Rebuild();
        scroll.ScrollToTop();
    }

    /// The board changed. A change made here is drawn by the control that made it; one from elsewhere (a guest, the AI,
    /// an undo) redraws the pane, but not under a text box being typed in or a slider being dragged: those keep their
    /// place, the parts that only show values follow, and the rest catches up when the hands are off.
    private void OnSnapshotChanged()
    {
        if (disposed || applying) return;
        if (!active)
        {
            stale = true;
            return;
        }
        if (shownId is not null && state.FindLiveItem(shownId) is not null && (IsKeyboardFocusWithin || IsMouseCaptureWithin))
        {
            stale = true;
            refreshLive?.Invoke();
            return;
        }
        Rebuild();
    }

    private void OnFocusLeft(object sender, KeyboardFocusChangedEventArgs e) => CatchUpLater();

    private void OnCaptureLeft(object sender, MouseEventArgs e) => CatchUpLater();

    private void CatchUpLater()
    {
        if (!stale || disposed) return;
        Dispatcher.BeginInvoke(new Action(() =>
        {
            if (disposed || !stale || !active || IsKeyboardFocusWithin || IsMouseCaptureWithin) return;
            Rebuild();
        }), DispatcherPriority.Background);
    }

    private void OnFlashTick(object? sender, EventArgs e)
    {
        flashTimer.Stop();
        flash.Visibility = Visibility.Collapsed;
    }

    /// A line under the pane for a while: what a copy, an export or a conversion came to.
    private void Flash(string text, bool problem = false)
    {
        if (disposed) return;
        flash.Text = Hangul.KeepAll(text);
        flash.Foreground = problem ? Theme.P.Danger : Theme.P.TextDim;
        flash.Visibility = Visibility.Visible;
        flashTimer.Stop();
        flashTimer.Start();
    }

    private void CopyText(string text, string done) => Flash(Launch.Copied(Launch.Copy(text), done));

    // ── changing the board ──────────────────────────────────────────────────────────────────────

    /// Typing not yet sent (each text box waits TextCommitMs after the last key) goes out now.
    private void Flush()
    {
        if (flushers.Count == 0) return;
        foreach (var flush in flushers.ToArray()) flush();
    }

    /// The ops applied; false (and a line saying so) when the board could not take them.
    private bool Commit(IReadOnlyList<BoardOp> ops)
    {
        if (disposed || ops.Count == 0) return false;
        bool was = applying;
        applying = true;
        try
        {
            state.ApplyOps(ops);
            return true;
        }
        catch (Exception e) when (e is ObjectDisposedException or KeyNotFoundException or IOException or UnauthorizedAccessException)
        {
            Log.Error("board work card", e);
            Flash(Tr("변경 내용을 저장하지 못했습니다. 다시 시도가 필요합니다.", "Could not save the change. Please try again."), true);
            return false;
        }
        finally
        {
            applying = was;
        }
    }

    /// A change that redraws the pane (a button, a choice).
    private void Apply(IReadOnlyList<BoardOp> ops)
    {
        Flush();
        if (Commit(ops)) Rebuild();
    }

    /// A change from a control that stays as it is (a slider being dragged, a text box being typed in): only the
    /// parts that show values follow.
    private void ApplyLive(string itemId, IReadOnlyList<BoardOp> ops)
    {
        if (state.FindLiveItem(itemId) is null) return;
        if (Commit(ops)) refreshLive?.Invoke();
    }

    private BoardOpFactory Ops => state.Session.Ops;

    // ── building ────────────────────────────────────────────────────────────────────────────────

    private void Add(UIElement element) => body.Children.Add(element);

    private void Rebuild()
    {
        if (disposed) return;
        Flush();
        flushers.Clear();
        stale = false;
        refreshLive = null;
        if (fontPopup is not null) fontPopup.IsOpen = false;
        fontPopup = null;
        body.Children.Clear();

        var selected = new List<BoardItem>();
        foreach (string id in state.SelectedItemIds)
            if (state.FindLiveItem(id) is { } live) selected.Add(live);

        if (selected.Count == 0)
        {
            Forget(null);
            BuildEmpty();
            return;
        }
        if (selected.Count > 1)
        {
            Forget(null);
            BuildSeveral(selected);
            return;
        }

        var item = state.FindLiveItem(state.PrimarySelectedId) ?? selected[0];
        Forget(item.Id);
        Header(item);
        CommonRow([item]);
        switch (item.Kind)
        {
            case BoardItemKind.ColorToken:
                BuildColor(item);
                break;
            case BoardItemKind.Image:
                BuildImage(item);
                break;
            case BoardItemKind.Compare:
                BuildCompare(item);
                break;
            case BoardItemKind.Typo:
                BuildTypo(item);
                break;
            case BoardItemKind.FilePin:
                BuildFilePin(item);
                break;
            case BoardItemKind.Markdown:
                BuildMarkdown(item);
                break;
            case BoardItemKind.Sticky:
                BuildSticky(item);
                break;
            default:
                BuildAiTask(item);
                break;
        }
    }

    /// Another card (or none) is shown: what was picked for the last one goes.
    private void Forget(string? id)
    {
        if (shownId == id) return;
        shownId = id;
        pickedStep = null;
        fixNote = null;
    }

    private void Header(BoardItem item)
    {
        var tile = new SmoothBorder { Width = 36, Height = 36, CornerRadius = Radii.Row(9), VerticalAlignment = VerticalAlignment.Top };
        switch (item.Kind)
        {
            case BoardItemKind.ColorToken:
                tile.Background = BoardDockPanel.Frozen(SeedOf(item.ColorToken ?? new BoardColorToken()));
                break;
            case BoardItemKind.Sticky:
                tile.Background = BoardDockPanel.Frozen(StickyTint(item.Sticky?.ColorSlot ?? StickyColor.Amber));
                break;
            case BoardItemKind.AiTask:
                tile.Background = Theme.P.Tile;
                tile.Child = Theme.Sparkle(16, Theme.P.TileFg);
                break;
            default:
                tile.Background = Theme.P.Tile;
                tile.Child = Theme.Glyph(KindGlyph(item.Kind), 15, Theme.P.TileFg);
                break;
        }

        string kind = BoardDockPanel.KindLabel(item.Kind);
        string? frame = item.FrameId is { } frameId ? state.Doc.Frames.FirstOrDefault(f => f.Id == frameId)?.Title : null;
        string sub = string.IsNullOrWhiteSpace(frame) ? kind : kind + " · " + frame.Trim();
        var title = Theme.T(BoardDockPanel.CardLabel(item), 14, Theme.P.Text, Theme.Semi);
        var under = Theme.T(sub, 11.5, Theme.P.TextDim, Theme.Regular);
        under.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(title);
        words.Children.Add(under);

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(tile);
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        Add(row);
    }

    private static char KindGlyph(BoardItemKind kind) => kind switch
    {
        BoardItemKind.Image => G.Camera,
        BoardItemKind.Compare => G.Tab,
        BoardItemKind.Typo => G.Keyboard,
        BoardItemKind.FilePin => G.Attach,
        _ => G.Document,
    };

    /// What every card has: 압정, 복제, the order, 삭제. For several cards at once too.
    private void CommonRow(IReadOnlyList<BoardItem> targets)
    {
        bool locked = targets.All(t => t.Locked);
        var pin = BoardDockPanel.ToggleChip(Tr("압정", "Pin"), locked, () => SetLocked(targets, !locked), G.Pin);
        pin.ToolTip = locked ? Tr("압정 빼기", "Unpin") : Tr("압정으로 고정", "Pin in place");
        pin.HorizontalAlignment = HorizontalAlignment.Left;

        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        // an AI task card stands for one run: a copy of it would stand for none
        if (targets.All(t => t.Kind != BoardItemKind.AiTask))
            tools.Children.Add(BoardDockPanel.IconButton(G.Copy, Tr("복제", "Duplicate"), () => Duplicate(targets)));
        tools.Children.Add(BoardDockPanel.IconButton(G.Up, Tr("맨 앞으로", "Bring to front"), () => Reorder(targets, front: true)));
        tools.Children.Add(BoardDockPanel.IconButton(G.Down, Tr("맨 뒤로", "Send to back"), () => Reorder(targets, front: false)));
        tools.Children.Add(BoardDockPanel.IconButton(G.Delete, Tr("삭제", "Delete"), () => Delete(targets), ink: Theme.P.Danger));

        var both = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        both.Children.Add(pin);
        both.Children.Add(tools);
        Add(both);
    }

    private void SetLocked(IReadOnlyList<BoardItem> targets, bool on)
    {
        string batch = BoardOpFactory.NewBatchId();
        Apply(targets.Select(t => Ops.SetField(t.Id, "locked", on, batch)).ToList());
    }

    private void Duplicate(IReadOnlyList<BoardItem> targets)
    {
        const double Offset = 24;
        long now = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        string batch = BoardOpFactory.NewBatchId();
        double z = state.NextZ();
        var ops = new List<BoardOp>();
        var ids = new List<string>();
        foreach (var target in targets)
        {
            var copy = BoardJson.Clone(target);
            copy.Id = BoardOpFactory.NewId();
            copy.X += Offset;
            copy.Y += Offset;
            copy.Z = z++;
            copy.Locked = false;
            copy.CreatedAt = now;
            copy.UpdatedAt = now;
            copy.DeletedAt = null;
            if (copy.Markdown is { } markdown)
            {
                // two cards writing one .md file would overwrite each other: the copy starts unlinked
                markdown.LinkedMdPath = null;
                markdown.EditingBy = null;
            }
            ops.Add(Ops.UpsertItem(copy, batch));
            ids.Add(copy.Id);
        }
        Flush();
        if (Commit(ops)) state.SetSelection(ids, ids[0]);
    }

    private void Reorder(IReadOnlyList<BoardItem> targets, bool front)
    {
        string batch = BoardOpFactory.NewBatchId();
        var ordered = targets.OrderBy(t => t.Z).ToList();
        double start = front
            ? state.NextZ()
            : state.Doc.Items.Where(i => i.DeletedAt is null).Select(i => i.Z).DefaultIfEmpty(0).Min() - ordered.Count;
        var ops = new List<BoardOp>();
        for (int i = 0; i < ordered.Count; i++) ops.Add(Ops.SetField(ordered[i].Id, "z", start + i, batch));
        Apply(ops);
    }

    private void Delete(IReadOnlyList<BoardItem> targets)
    {
        string batch = BoardOpFactory.NewBatchId();
        var ops = targets.Select(t => Ops.DeleteItem(t.Id, batch)).ToList();
        ops.AddRange(BoardDeletes.EmptiedFrames(state.Doc, Ops, targets.Select(t => t.Id).ToHashSet(StringComparer.Ordinal), batch));
        Apply(ops);
    }

    // ── nothing selected, several selected ──────────────────────────────────────────────────────

    private void BuildEmpty()
    {
        var doc = state.Doc;
        int cards = doc.Items.Count(i => i.DeletedAt is null);
        int open = doc.Comments.Count(c => !c.Resolved);
        string title = string.IsNullOrWhiteSpace(doc.Meta.Title) ? Tr("제목 없는 보드", "Untitled board") : doc.Meta.Title.Trim();
        Add(BoardDockPanel.Wrapped(title, 15, Theme.P.Text, weight: Theme.Semi));

        var counts = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        foreach (string line in new[]
        {
            Tr($"카드 {cards}개", $"{cards} cards"),
            Tr($"프레임 {doc.Frames.Count}개", $"{doc.Frames.Count} frames"),
            Tr($"열린 코멘트 {open}개", $"{open} open comments"),
        })
        {
            var pill = BoardDockPanel.Pill(line, Theme.P.TextDim, Theme.P.Well);
            pill.Margin = new Thickness(0, 0, 6, 6);
            counts.Children.Add(pill);
        }
        Add(counts);

        var hint = BoardDockPanel.Wrapped(Tr("카드를 선택하면 세부 정보가 여기에 표시됩니다.", "Select a card to see its details here."), 12, Theme.P.TextDim, keepWords: true);
        hint.Margin = new Thickness(0, 8, 0, 0);
        Add(hint);

        Add(BoardDockPanel.Section(Tr("빠르게 추가", "Quick add")));
        var grid = new UniformGrid { Columns = 2 };
        AddQuick(grid, BoardItemKind.ColorToken, G.Palette, 0);
        AddQuick(grid, BoardItemKind.Typo, G.Keyboard, 1);
        AddQuick(grid, BoardItemKind.Sticky, G.Tag, 2);
        AddQuick(grid, BoardItemKind.Markdown, G.Document, 3);
        Add(grid);
    }

    private void AddQuick(UniformGrid grid, BoardItemKind kind, char glyph, int index)
    {
        var button = BoardDockPanel.TextButton(BoardDockPanel.KindLabel(kind), () => QuickAdd(kind), glyph);
        button.HorizontalAlignment = HorizontalAlignment.Stretch;
        button.Height = 32;
        button.Margin = new Thickness(index % 2 == 0 ? 0 : 3, 0, index % 2 == 0 ? 3 : 0, 6);
        grid.Children.Add(button);
    }

    private void QuickAdd(BoardItemKind kind)
    {
        var item = BoardItem.Create(kind, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        switch (kind)
        {
            case BoardItemKind.ColorToken:
                item.W = 320;
                item.H = 150;
                if (item.ColorToken is { } token)
                {
                    token.SourceMode = ColorSourceMode.Seed;
                    token.SeedHex = ColorBook.Hex(Theme.P.Accent.Color);
                }
                break;
            case BoardItemKind.Typo:
                item.W = 340;
                item.H = 170;
                if (item.Typo is { } typo)
                {
                    typo.FontFamily = DefaultTypoFamily;
                    typo.SampleText = Tr("빛이 머무는 자리 Aa 123", "Where the light stays Aa 123");
                }
                break;
            case BoardItemKind.Markdown:
                item.W = 320;
                item.H = 220;
                if (item.Markdown is { } markdown) markdown.Title = Tr("새 문서", "New document");
                break;
            default:
                item.W = 220;
                item.H = 160;
                if (item.Sticky is { } sticky) sticky.ColorSlot = state.ActiveStickyColor;
                break;
        }
        Point at = BoardDockPanel.SendTarget(state, this, addCount++);
        item.X = at.X;
        item.Y = at.Y;
        item.Z = state.NextZ();
        if (Commit([Ops.UpsertItem(item, BoardOpFactory.NewBatchId())])) state.SetSelection([item.Id], item.Id, openWorkCardDock: true);
    }

    private void BuildSeveral(List<BoardItem> selected)
    {
        Add(Theme.T(Tr($"카드 {selected.Count}개 선택", $"{selected.Count} cards selected"), 14, Theme.P.Text, Theme.Semi));
        var kinds = selected.GroupBy(i => i.Kind).Select(g => BoardDockPanel.KindLabel(g.Key) + " " + g.Count().ToString(CultureInfo.CurrentCulture));
        var under = BoardDockPanel.Wrapped(string.Join(" · ", kinds), 11.5, Theme.P.TextDim);
        under.Margin = new Thickness(0, 3, 0, 0);
        Add(under);
        CommonRow(selected);
        var hint = BoardDockPanel.Wrapped(Tr("카드 하나를 선택하면 종류에 맞는 설정이 표시됩니다.", "Select a single card to see the settings of its kind."), 12, Theme.P.TextDim, keepWords: true);
        hint.Margin = new Thickness(0, 14, 0, 0);
        Add(hint);
    }

    // ── shared rows ─────────────────────────────────────────────────────────────────────────────

    private static Grid Labeled(string label, FrameworkElement control, double labelWidth = LabelWidth)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(Theme.T(label, 12, Theme.P.TextDim, Theme.Regular));
        control.HorizontalAlignment = HorizontalAlignment.Right;
        Grid.SetColumn(control, 1);
        row.Children.Add(control);
        return row;
    }

    private static Grid KeyValue(string key, string value, bool mono = false)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(Theme.T(key, 12, Theme.P.TextDim, Theme.Regular));
        var words = Theme.T(value, 12, Theme.P.Text, Theme.Regular);
        if (mono) words.FontFamily = Theme.Mono;
        words.HorizontalAlignment = HorizontalAlignment.Right;
        words.Margin = new Thickness(12, 0, 0, 0);
        words.ToolTip = value;
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        return row;
    }

    /// A text box whose text goes to the card a moment after the last key (and when the box is left), a run of typing
    /// as one undo step. `makeOp` turns the text and that step's batch into the op.
    private TextBox BoundText(string itemId, string value, bool multiline, int maxLength, Func<string, string, BoardOp> makeOp)
    {
        var box = BoardDockPanel.TextInput(value, multiline);
        box.MaxLength = maxLength;
        string sent = value;
        string batch = BoardOpFactory.NewBatchId();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(TextCommitMs) };
        void Send()
        {
            timer.Stop();
            string text = box.Text;
            if (text == sent) return;
            sent = text;
            ApplyLive(itemId, [makeOp(text, batch)]);
        }
        timer.Tick += (_, _) => Send();
        box.TextChanged += (_, _) =>
        {
            timer.Stop();
            timer.Start();
        };
        box.LostKeyboardFocus += (_, _) =>
        {
            Send();
            batch = BoardOpFactory.NewBatchId(); // the next visit to the box is a step of its own
        };
        if (!multiline)
        {
            box.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Enter) return;
                Send();
                e.Handled = true;
            };
        }
        flushers.Add(Send);
        return box;
    }

    /// A slider whose value goes to the card while it is dragged, the whole drag as one undo step.
    private LevelSlider BoundSlider(string itemId, int value, int min, int max, Func<int, string> label, Func<int, string, BoardOp> makeOp)
    {
        var slider = new LevelSlider(Math.Clamp(value, min, max), min, max, label);
        string? batch = null;
        int sent = slider.Value;
        void Send(int v)
        {
            if (v == sent) return;
            sent = v;
            batch ??= BoardOpFactory.NewBatchId();
            ApplyLive(itemId, [makeOp(v, batch)]);
        }
        slider.Moved += Send;
        slider.Picked += v =>
        {
            Send(v);
            batch = null;
        };
        return slider;
    }

    // ── 이미지 ──────────────────────────────────────────────────────────────────────────────────

    private void BuildImage(BoardItem item)
    {
        var image = item.Image ?? new BoardImage();
        string id = item.Id;

        Add(BoardDockPanel.Section(Tr("원본", "Original")));
        Add(KeyValue(Tr("크기", "Size"), image.OriginalWidth > 0 && image.OriginalHeight > 0
            ? $"{image.OriginalWidth} × {image.OriginalHeight} px"
            : Tr("알 수 없음", "Unknown")));
        Add(KeyValue(Tr("형식", "Format"), (string.IsNullOrEmpty(image.Extension) ? "png" : image.Extension).ToUpperInvariant()));

        Add(BoardDockPanel.Section(Tr("보기 필터", "View filter"), Tr("원본은 그대로", "The original is kept")));
        var filters = new WrapPanel();
        foreach (var (filter, label) in new[]
        {
            (ImageFilter.Normal, Tr("원본", "Original")),
            (ImageFilter.ValueL, Tr("명도(L*)", "Value (L*)")),
            (ImageFilter.FlipH, Tr("좌우 반전", "Flip horizontal")),
            (ImageFilter.FlipV, Tr("상하 반전", "Flip vertical")),
            (ImageFilter.Protan, Tr("적록(Protan)", "Red-green (Protan)")),
            (ImageFilter.Deutan, Tr("녹적(Deutan)", "Green-red (Deutan)")),
            (ImageFilter.Tritan, Tr("청황(Tritan)", "Blue-yellow (Tritan)")),
        })
        {
            var picked = filter;
            var chip = BoardDockPanel.ToggleChip(label, image.Filter == filter, () => Apply([Ops.SetField(id, "image.filter", picked, BoardOpFactory.NewBatchId())]));
            chip.Margin = new Thickness(0, 0, 6, 6);
            filters.Children.Add(chip);
        }
        Add(filters);

        var palette = image.PaletteHex.Select(h => ColorBook.Parse(h)).OfType<Color>().Take(12).ToList();
        if (palette.Count > 0)
        {
            Add(BoardDockPanel.Section(Tr("추출 팔레트", "Extracted palette"), Tr("눌러서 HEX 복사", "Click to copy HEX")));
            var swatches = new WrapPanel();
            foreach (Color color in palette)
            {
                string hex = ColorBook.Hex(color);
                var swatch = SwatchButton(color, hex, () => CopyText(hex, Tr($"{hex} 복사 완료", $"{hex} copied")));
                swatch.Margin = new Thickness(0, 0, 6, 6);
                swatches.Children.Add(swatch);
            }
            Add(swatches);
            var make = BoardDockPanel.TextButton(Tr("컬러 토큰 카드 만들기", "Make a color token card"), () => TokenFromPalette(item, palette), G.Palette);
            make.Margin = new Thickness(0, 4, 0, 0);
            Add(make);
        }

        if (BoardDockPanel.WebLink(BoardMcpBackend.SourceUrlOf(state.Doc, id)) is { } link)
        {
            Add(BoardDockPanel.Section(Tr("출처", "Source")));
            Add(LinkChip(link));
        }
    }

    /// A colour and its code, as a button.
    private static SmoothBorder SwatchButton(Color color, string hex, Action click)
    {
        var dot = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Background = BoardDockPanel.Frozen(color), Margin = new Thickness(0, 0, 6, 0) };
        var code = Theme.T(hex, 11, Theme.P.Text, Theme.Regular, false);
        code.FontFamily = Theme.Mono;
        var both = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        both.Children.Add(dot);
        both.Children.Add(code);
        var b = new SmoothBorder
        {
            Child = both,
            Height = 26,
            Padding = new Thickness(7, 0, 9, 0),
            CornerRadius = Radii.Control(7, 26),
            Background = Theme.P.Well,
            Cursor = Cursors.Hand,
            ToolTip = Tr($"{hex} 복사", $"Copy {hex}"),
        };
        AutomationProperties.SetName(b, Tr($"{hex} 복사", $"Copy {hex}"));
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    /// A source link as a chip: the site's name, the whole address in its tooltip; a click opens it in the browser.
    private static SmoothBorder LinkChip(Uri link)
    {
        var icon = Theme.Glyph(G.Link, 11, Theme.P.AccentText);
        icon.Margin = new Thickness(0, 0, 6, 0);
        var host = Theme.T(link.Host, 11.5, Theme.P.AccentText, Theme.Medium);
        host.TextDecorations = TextDecorations.Underline;
        var both = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        both.Children.Add(icon);
        both.Children.Add(host);
        var chip = new SmoothBorder
        {
            Child = both,
            Height = 26,
            MaxWidth = BoardDockPanel.ContentWidth,
            Padding = new Thickness(9, 0, 10, 0),
            CornerRadius = Radii.Control(7, 26),
            Background = Theme.P.AccentSoft,
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            ToolTip = link.AbsoluteUri,
        };
        AutomationProperties.SetName(chip, Tr($"출처 열기 ({link.Host})", $"Open source: {link.Host}"));
        chip.MouseLeftButtonUp += (_, e) =>
        {
            BoardDockPanel.OpenLink(link);
            e.Handled = true;
        };
        return chip;
    }

    private void TokenFromPalette(BoardItem image, List<Color> palette)
    {
        var card = BoardItem.Create(BoardItemKind.ColorToken, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds());
        card.W = 320;
        card.H = 150;
        (card.X, card.Y) = BoardPlacement.Beside(image);
        card.Z = state.NextZ();
        card.FrameId = image.FrameId;
        if (card.ColorToken is { } token)
        {
            token.SourceMode = ColorSourceMode.Selection;
            token.PaletteHex = palette.Select(ColorBook.Hex).ToList();
            token.SeedHex = ColorBook.Hex(palette[0]);
        }
        Flush();
        if (Commit([Ops.UpsertItem(card, BoardOpFactory.NewBatchId())])) state.SetSelection([card.Id], card.Id, openWorkCardDock: true);
    }

    // ── 비교 ────────────────────────────────────────────────────────────────────────────────────

    private void BuildCompare(BoardItem item)
    {
        const string SplitKey = "split", DiffKey = "diff";
        var compare = item.Compare ?? new BoardCompare();
        string id = item.Id;

        Add(BoardDockPanel.Section(Tr("보기 방식", "View")));
        var mode = new Segmented(new (string value, string label)[] { (SplitKey, Tr("스플릿", "Split")), (DiffKey, Tr("디프", "Diff")) }, compare.Mode == CompareMode.Diff ? DiffKey : SplitKey);
        mode.Fill();
        mode.Picked += key => Apply([Ops.SetField(id, "compare.mode", key == DiffKey ? CompareMode.Diff : CompareMode.Split, BoardOpFactory.NewBatchId())]);
        Add(mode);

        Add(BoardDockPanel.Section(Tr("분할 위치", "Split position")));
        int percent = (int)Math.Round(Math.Clamp(compare.SplitRatio, 0, 1) * 100);
        var ratio = BoundSlider(id, percent, 0, 100, v => v.ToString(CultureInfo.CurrentCulture) + "%", (v, batch) => Ops.SetField(id, "compare.splitRatio", v / 100.0, batch));
        Add(Labeled(Tr("A 쪽", "A side"), ratio));

        var swap = BoardDockPanel.TextButton(Tr("A와 B 바꾸기", "Swap A and B"), () =>
        {
            string batch = BoardOpFactory.NewBatchId();
            Apply(
            [
                Ops.SetField(id, "compare.assetHashA", compare.AssetHashB, batch),
                Ops.SetField(id, "compare.extensionA", compare.ExtensionB, batch),
                Ops.SetField(id, "compare.assetHashB", compare.AssetHashA, batch),
                Ops.SetField(id, "compare.extensionB", compare.ExtensionA, batch),
            ]);
        }, G.Sync);
        swap.Margin = new Thickness(0, 8, 0, 0);
        Add(swap);
    }

    // ── 글꼴 견본 ───────────────────────────────────────────────────────────────────────────────

    private void BuildTypo(BoardItem item)
    {
        var typo = item.Typo ?? new BoardTypo();
        string id = item.Id;
        bool boardFont = BoardAssets.IsSha256(typo.AssetHash);

        Add(BoardDockPanel.Section(Tr("글꼴", "Font"), boardFont ? Tr("보드에 담긴 글꼴 파일", "A font file kept in the board") : Tr("설치된 글꼴", "Installed font")));
        var family = BoundText(id, typo.FontFamily ?? "", false, 80, (text, batch) =>
            Ops.SetField(id, "typo.fontFamily", text.Trim().Length == 0 ? null : text.Trim(), batch));
        var familyWell = BoardDockPanel.Well(family);
        var pick = BoardDockPanel.IconButton(G.ChevronDown, Tr("설치된 글꼴에서 고르기", "Pick from installed fonts"), () => OpenFontList(family, familyWell), glyphSize: 10);
        pick.Margin = new Thickness(6, 0, 0, 0);
        var familyRow = new Grid();
        familyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        familyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        familyRow.Children.Add(familyWell);
        Grid.SetColumn(pick, 1);
        familyRow.Children.Add(pick);
        Add(familyRow);

        Add(BoardDockPanel.Section(Tr("견본 문장", "Sample text")));
        var sample = BoundText(id, typo.SampleText, true, 2000, (text, batch) => Ops.SetField(id, "typo.sampleText", text, batch));
        sample.MinHeight = 54;
        sample.MaxHeight = 140;
        sample.VerticalAlignment = VerticalAlignment.Top;
        Add(BoardDockPanel.Well(sample, multiline: true));

        Add(BoardDockPanel.Section(Tr("값", "Values")));
        Add(Labeled(Tr("크기", "Size"), BoundSlider(id, (int)Math.Round(typo.FontSize), 6, 200, v => v.ToString(CultureInfo.CurrentCulture) + "px",
            (v, batch) => Ops.SetField(id, "typo.fontSize", (double)v, batch))));
        Add(Labeled(Tr("줄 높이", "Line height"), BoundSlider(id, (int)Math.Round(typo.LineHeight * 100), 60, 300, v => (v / 100.0).ToString("0.00", CultureInfo.CurrentCulture),
            (v, batch) => Ops.SetField(id, "typo.lineHeight", v / 100.0, batch))));
        Add(Labeled(Tr("자간", "Letter spacing"), BoundSlider(id, (int)Math.Round(typo.LetterSpacing), -20, 60, v => v.ToString(CultureInfo.CurrentCulture) + "px",
            (v, batch) => Ops.SetField(id, "typo.letterSpacing", (double)v, batch))));

        Add(BoardDockPanel.Section(Tr("빠진 글자 검사", "Missing glyphs")));
        var note = BoardDockPanel.Wrapped("", 12, Theme.P.TextDim);
        Add(note);
        void Check()
        {
            var now = state.FindLiveItem(id)?.Typo ?? typo;
            var (text, ink) = GlyphNote(now);
            note.Text = text;
            note.Foreground = ink;
        }
        refreshLive = Check;
        Check();
    }

    /// The installed fonts under the family field, narrowed to what is typed in it.
    private void OpenFontList(TextBox family, FrameworkElement under)
    {
        if (fontPopup is { IsOpen: true })
        {
            fontPopup.IsOpen = false;
            return;
        }
        fontFamilies ??= TypoInspect.ListSystemFontFamilies();
        string typed = family.Text.Trim();
        var matches = fontFamilies.Where(f => typed.Length == 0 || f.Contains(typed, StringComparison.OrdinalIgnoreCase)).Take(MaxFontRows).ToList();
        // a whole name typed in matches itself alone: the list then shows every font
        if (matches.Count <= 1) matches = fontFamilies.Take(MaxFontRows).ToList();

        var list = new StackPanel { Margin = new Thickness(4) };
        var popup = new Popup { PlacementTarget = under, Placement = PlacementMode.Bottom, VerticalOffset = 4, StaysOpen = false, AllowsTransparency = true, PopupAnimation = PopupAnimation.None };
        foreach (string name in matches)
        {
            string picked = name;
            var row = new SmoothBorder
            {
                Child = Theme.T(name, 12.5, Theme.P.Text, Theme.Regular),
                Padding = new Thickness(9, 5, 9, 6),
                CornerRadius = Radii.Row(6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
            };
            AutomationProperties.SetName(row, name);
            row.MouseEnter += (_, _) => row.Background = Theme.P.Hover;
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonUp += (_, e) =>
            {
                popup.IsOpen = false;
                family.Text = picked;
                Flush();
                e.Handled = true;
            };
            list.Children.Add(row);
        }
        var listScroll = new ScrollViewer
        {
            Content = list,
            MaxHeight = 260,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = Launcher.ThinScroll(),
            Focusable = false,
        };
        popup.Child = new SmoothBorder
        {
            Child = listScroll,
            Width = Math.Max(180, under.ActualWidth),
            Background = UiStyle.Dew ? Theme.P.Dew.Menu : BoardDockPanel.Frozen(ColorPair.Over(Theme.P.Popup.Color, Theme.P.Solid.Color)),
            BorderBrush = Theme.P.PopupLine,
            BorderThickness = new Thickness(1),
            CornerRadius = Radii.Menu(8),
        };
        fontPopup = popup;
        popup.IsOpen = true;
    }

    /// Which characters of the sample the card's font cannot draw, as a line and its colour.
    private (string text, Brush ink) GlyphNote(BoardTypo typo)
    {
        Brush warn = BoardDockPanel.Frozen(colors.Warn), ok = BoardDockPanel.Frozen(colors.Ok);
        string sample = typo.SampleText ?? "";
        if (sample.Trim().Length == 0) return (Tr("견본 문장을 입력하면 빠진 글자를 확인합니다.", "Type a sample to check for missing glyphs."), Theme.P.TextDim);
        bool boardFont = BoardAssets.IsSha256(typo.AssetHash);
        string family = (typo.FontFamily ?? "").Trim();
        if (!boardFont && family.Length == 0) return (Tr("글꼴을 정하면 빠진 글자를 확인합니다.", "Choose a font to check for missing glyphs."), Theme.P.TextDim);
        if (!boardFont)
        {
            fontFamilies ??= TypoInspect.ListSystemFontFamilies();
            if (!fontFamilies.Contains(family, StringComparer.OrdinalIgnoreCase))
                return (Tr("이 PC에 설치되지 않은 글꼴입니다. 다른 글꼴로 대신 표시됩니다.", "This font is not installed on this PC. Another font is shown in its place."), warn);
        }
        if (LoadFace(typo, boardFont, family) is not { } face)
            return (Tr("글꼴을 읽지 못했습니다. 글꼴 파일 확인이 필요합니다.", "Could not read the font. Please check the font file."), warn);
        var missing = TypoInspect.MissingCharacters(face, sample);
        if (missing.Count == 0) return (Tr("빠진 글자 없음", "No missing glyphs"), ok);
        string shown = string.Join(" ", missing.Take(MaxMissingShown).Select(r => r.ToString())) + (missing.Count > MaxMissingShown ? " …" : "");
        return (Tr($"빠진 글자 {missing.Count}개 ({shown})", $"{missing.Count} missing glyphs: {shown}"), warn);
    }

    private GlyphTypeface? LoadFace(BoardTypo typo, bool boardFont, string family)
    {
        try
        {
            if (boardFont)
            {
                string path = BoardAssets.AssetPath(state.BoardDir, typo.AssetHash ?? "", typo.AssetExtension ?? "otf");
                return File.Exists(path) ? new GlyphTypeface(new Uri(path)) : null;
            }
            var typeface = new Typeface(new FontFamily(family), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            return typeface.TryGetGlyphTypeface(out var face) ? face : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException or FormatException)
        {
            Log.Error("board font", e);
            return null;
        }
    }

    // ── 파일 ────────────────────────────────────────────────────────────────────────────────────

    private void BuildFilePin(BoardItem item)
    {
        var pin = item.FilePin ?? new BoardFilePin();
        bool embedded = pin.StorageMode == FilePinStorageMode.Embedded;
        bool hasLocal = pin.LocalPath is { Length: > 0 } local && File.Exists(local);

        Add(BoardDockPanel.Section(Tr("파일", "File")));
        Add(KeyValue(Tr("이름", "Name"), string.IsNullOrWhiteSpace(pin.FileName) ? Tr("이름 없음", "No name") : pin.FileName));
        Add(KeyValue(Tr("형식", "Format"), string.IsNullOrEmpty(pin.Extension) ? Tr("알 수 없음", "Unknown") : pin.Extension.ToUpperInvariant()));
        Add(KeyValue(Tr("크기", "Size"), BoardDockPanel.BytesLabel(pin.Bytes)));
        if (BoardAssets.IsSha256(pin.Sha256) && pin.Sha256 is { } hash)
        {
            var row = KeyValue("SHA-256", hash[..12] + "…", mono: true);
            row.Cursor = Cursors.Hand;
            row.Background = Brushes.Transparent;
            row.ToolTip = Tr("눌러서 전체 해시 복사", "Click to copy the full hash");
            row.MouseLeftButtonUp += (_, e) =>
            {
                CopyText(hash, Tr("SHA-256 복사 완료", "SHA-256 copied"));
                e.Handled = true;
            };
            Add(row);
        }

        Add(BoardDockPanel.Section(Tr("보관", "Storage")));
        var badge = embedded
            ? BoardDockPanel.Pill(Tr("보드에 내장", "Kept in the board"), Theme.P.AccentText, Theme.P.AccentSoft)
            : BoardDockPanel.Pill(Tr("로컬 전용", "This PC only"), Theme.P.TextDim, Theme.P.Well);
        Add(badge);
        var about = BoardDockPanel.Wrapped(embedded
            ? Tr("파일이 보드 안에 복사되어 있어 공유한 사람도 내려받을 수 있습니다.", "The file is copied into the board, so people it is shared with can download it.")
            : Tr("파일은 이 PC의 원래 위치에만 있고 보드에는 위치만 기록됩니다.", "The file stays where it is on this PC; the board only keeps its location."),
            12, Theme.P.TextDim, keepWords: true);
        about.Margin = new Thickness(0, 8, 0, 0);
        Add(about);

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var target = embedded ? FilePinStorageMode.LocalPath : FilePinStorageMode.Embedded;
        var convert = BoardDockPanel.TextButton(embedded ? Tr("로컬 전용으로 바꾸기", "Keep on this PC only") : Tr("보드에 내장하기", "Copy into the board"), () => ConvertPin(item, target), G.Sync);
        convert.Margin = new Thickness(0, 0, 6, 6);
        buttons.Children.Add(convert);
        if (hasLocal && pin.LocalPath is { } path)
        {
            var reveal = BoardDockPanel.TextButton(Tr("폴더에서 보기", "Show in folder"), () => Launch.Reveal(path), G.Folder);
            reveal.Margin = new Thickness(0, 0, 6, 6);
            buttons.Children.Add(reveal);
        }
        Add(buttons);
    }

    /// The pin moved to the other storage. Embedding copies the file (up to 200 MB) off the UI thread.
    private async void ConvertPin(BoardItem item, FilePinStorageMode target)
    {
        if (converting || item.FilePin is not { } pin) return;
        converting = true;
        string id = item.Id;
        string dir = state.BoardDir;
        try
        {
            if (target == FilePinStorageMode.Embedded) Flash(Tr("파일을 보드에 복사하는 중입니다.", "Copying the file into the board."));
            var moved = await Task.Run(() => BoardAssets.ConvertPinStorage(dir, pin, target));
            if (disposed || state.FindLiveItem(id) is null) return;
            string batch = BoardOpFactory.NewBatchId();
            Apply(
            [
                Ops.SetField(id, "filePin.storageMode", moved.StorageMode, batch),
                Ops.SetField(id, "filePin.sha256", moved.Sha256, batch),
                Ops.SetField(id, "filePin.bytes", moved.Bytes, batch),
            ]);
            Flash(target == FilePinStorageMode.Embedded ? Tr("보드에 내장했습니다.", "Copied into the board.") : Tr("로컬 전용으로 바꿨습니다.", "Now kept on this PC only."));
        }
        catch (BoardFileTooLargeException)
        {
            long limitMb = BoardAssets.EmbedHardMaxBytes / (1024 * 1024);
            Flash(Tr($"{limitMb} MB를 넘는 파일은 보드에 내장할 수 없습니다. 로컬 전용으로 유지합니다.", $"A file over {limitMb} MB cannot be copied into the board. It stays on this PC only."), true);
        }
        catch (FileNotFoundException)
        {
            Flash(Tr("원본 파일을 찾을 수 없습니다. 파일 위치 확인이 필요합니다.", "The original file was not found. Please check where it is."), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Error("board file pin", e);
            Flash(Tr("파일 보관 방식을 바꾸지 못했습니다. 다시 시도가 필요합니다.", "Could not change how the file is kept. Please try again."), true);
        }
        finally
        {
            converting = false;
        }
    }

    // ── 마크다운 ────────────────────────────────────────────────────────────────────────────────

    private void BuildMarkdown(BoardItem item)
    {
        var markdown = item.Markdown ?? new BoardMarkdown();
        string id = item.Id;

        Add(BoardDockPanel.Section(Tr("제목", "Title")));
        var title = BoundText(id, markdown.Title, false, 200, (text, batch) => Ops.SetField(id, "markdown.title", text, batch));
        Add(BoardDockPanel.Well(title));

        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (state.ActiveLeases.TryGetValue(id, out var lease) && lease.IsHeld(nowMs) && lease.ActorId != state.Manager.ActorId)
        {
            var busy = BoardDockPanel.Pill(Tr($"{lease.Nickname} 님이 편집 중", $"{lease.Nickname} is editing"), BoardDockPanel.Frozen(colors.Warn), Theme.P.Well);
            busy.Margin = new Thickness(0, 8, 0, 0);
            Add(busy);
        }

        var open = BoardDockPanel.TextButton(Tr("문서 보기에서 열기", "Open in document view"), () =>
        {
            Flush();
            state.RequestOpenInDocView(id);
        }, G.View, ButtonTone.Accent);
        open.Margin = new Thickness(0, 12, 0, 0);
        Add(open);

        Add(BoardDockPanel.Section(Tr("연결된 .md 파일", "Linked .md file")));
        if (markdown.LinkedMdPath is not { Length: > 0 } path)
        {
            Add(BoardDockPanel.Wrapped(Tr("연결된 파일 없음. 내용은 보드에만 저장됩니다.", "No linked file. The text is kept in the board only."), 12, Theme.P.TextDim, keepWords: true));
            return;
        }
        bool there = File.Exists(path);
        Add(KeyValue(Tr("파일", "File"), System.IO.Path.GetFileName(path)));
        var status = there
            ? BoardDockPanel.Pill(Tr("연결됨", "Linked"), BoardDockPanel.Frozen(colors.Ok), Theme.P.Well)
            : BoardDockPanel.Pill(Tr("파일을 찾을 수 없음", "File not found"), BoardDockPanel.Frozen(colors.Warn), Theme.P.Well);
        Add(status);
        if (there)
        {
            var reveal = BoardDockPanel.TextButton(Tr("폴더에서 보기", "Show in folder"), () => Launch.Reveal(path), G.Folder);
            reveal.Margin = new Thickness(0, 10, 0, 0);
            Add(reveal);
        }
    }

    // ── 포스트잇 ────────────────────────────────────────────────────────────────────────────────

    private void BuildSticky(BoardItem item)
    {
        var sticky = item.Sticky ?? new BoardSticky();
        string id = item.Id;

        Add(BoardDockPanel.Section(Tr("색", "Color")));
        var slots = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (slot, name) in new[]
        {
            (StickyColor.Amber, Tr("앰버", "Amber")),
            (StickyColor.Rose, Tr("로즈", "Rose")),
            (StickyColor.Mint, Tr("민트", "Mint")),
            (StickyColor.Sky, Tr("스카이", "Sky")),
            (StickyColor.Lavender, Tr("라벤더", "Lavender")),
            (StickyColor.Neutral, Tr("뉴트럴", "Neutral")),
        })
        {
            var picked = slot;
            bool on = sticky.ColorSlot == slot;
            var dot = new Ellipse { Width = 20, Height = 20, Fill = BoardDockPanel.Frozen(StickyTint(slot)) };
            var ring = new Border
            {
                Width = 30,
                Height = 30,
                CornerRadius = new CornerRadius(15),
                BorderThickness = new Thickness(2),
                BorderBrush = on ? Theme.P.Accent : Brushes.Transparent,
                Background = Brushes.Transparent,
                Margin = new Thickness(0, 0, 6, 0),
                Cursor = Cursors.Hand,
                Child = dot,
                ToolTip = name,
            };
            AutomationProperties.SetName(ring, name);
            AutomationProperties.SetItemStatus(ring, on ? Tr("선택됨", "Selected") : "");
            ring.MouseLeftButtonUp += (_, e) =>
            {
                state.ActiveStickyColor = picked;
                Apply([Ops.SetField(id, "sticky.colorSlot", picked, BoardOpFactory.NewBatchId())]);
                e.Handled = true;
            };
            slots.Children.Add(ring);
        }
        Add(slots);

        Add(BoardDockPanel.Section(Tr("내용", "Text")));
        var text = BoundText(id, sticky.Text, true, 4000, (value, batch) => Ops.SetField(id, "sticky.text", value, batch));
        text.MinHeight = 96;
        text.MaxHeight = 260;
        text.VerticalAlignment = VerticalAlignment.Top;
        Add(BoardDockPanel.Well(text, multiline: true));
    }

    /// The six sticky slots as swatches: the colours the tool pill's sticky picker shows for them (BoardToolPill), so
    /// one slot looks the same in both places. The note itself is drawn in the theme's tones (BoardPaintKit.StickyTones).
    private static Color StickyTint(StickyColor slot) => slot switch
    {
        StickyColor.Amber => Color.FromRgb(0xE8, 0xB9, 0x49),
        StickyColor.Rose => Color.FromRgb(0xE8, 0x7A, 0x96),
        StickyColor.Mint => Color.FromRgb(0x49, 0xC5, 0x96),
        StickyColor.Sky => Color.FromRgb(0x5C, 0xA4, 0xE8),
        StickyColor.Lavender => Color.FromRgb(0xA7, 0x8B, 0xFA),
        _ => Color.FromRgb(0x8E, 0x8E, 0x98),
    };

    // ── AI 작업 ─────────────────────────────────────────────────────────────────────────────────

    private void BuildAiTask(BoardItem item)
    {
        var task = item.AiTask ?? new BoardAiTask();
        string label = task.Status switch
        {
            AiTaskStatus.Running => Tr("진행 중", "Running"),
            AiTaskStatus.NeedsApproval => Tr("승인 대기", "Needs approval"),
            AiTaskStatus.Question => Tr("질문 대기", "Has a question"),
            AiTaskStatus.Done => Tr("완료", "Done"),
            _ => Tr("실패", "Failed"),
        };
        Brush tone = task.Status switch
        {
            AiTaskStatus.Running => Theme.P.AccentText,
            AiTaskStatus.NeedsApproval or AiTaskStatus.Question => BoardDockPanel.Frozen(colors.Warn),
            AiTaskStatus.Done => BoardDockPanel.Frozen(colors.Ok),
            _ => BoardDockPanel.Frozen(colors.Danger),
        };
        string source = task.SourceKind switch
        {
            AiTaskSource.Lab => Tr("디자인 실험실", "Design lab"),
            AiTaskSource.ExternalThread => Tr("외부 스레드", "External thread"),
            _ => Tr("AI 채팅", "AI chat"),
        };

        Add(BoardDockPanel.Section(Tr("상태", "Status"), source));
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal };
        var dot = new Ellipse { Width = 7, Height = 7, Fill = tone, Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        statusRow.Children.Add(dot);
        statusRow.Children.Add(Theme.T(label, 12.5, Theme.P.Text, Theme.Medium));
        var pill = new SmoothBorder { Child = statusRow, Background = Theme.P.Well, CornerRadius = Radii.Control(7), Padding = new Thickness(10, 4, 11, 5), HorizontalAlignment = HorizontalAlignment.Left };
        Add(pill);

        if (task.Status == AiTaskStatus.Running && state.Manager.Ai.ActiveOn(state.BoardId) is { } run && run.TaskItemId == item.Id)
        {
            string runId = run.RunId;
            var stop = BoardDockPanel.TextButton(Tr("중지", "Stop"), () =>
            {
                bool stopped = state.Manager.Ai.Stop(runId);
                Flash(stopped ? Tr("AI 작업을 중지하는 중입니다.", "Stopping the AI task.") : Tr("이미 끝난 작업입니다.", "The task has already ended."));
            }, G.Stop);
            stop.Margin = new Thickness(0, 10, 0, 0);
            Add(stop);
        }
        if (task.SourceKind == AiTaskSource.Lab && task.LabSessionId is { Length: > 0 } sessionId) LabButtons(task, sessionId);

        Add(BoardDockPanel.Section(Tr("요약", "Summary")));
        Add(BoardDockPanel.Wrapped(string.IsNullOrWhiteSpace(task.Summary) ? Tr("요약이 아직 없습니다.", "No summary yet.") : task.Summary, 12.5, Theme.P.TextDim));

        CardChips(Tr("만든 카드", "Cards it made"), task.ResultItemIds);
        CardChips(Tr("읽은 카드", "Cards it read"), task.SourceItemIds);
    }

    /// A lab task card's 실험 열기 (the session's screen in the lab) and, while the session runs, 중지. Each only when the
    /// host plugged the lab in.
    private void LabButtons(BoardAiTask task, string sessionId)
    {
        var lab = state.Manager.Lab;
        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        if (lab.CanOpen)
        {
            var open = BoardDockPanel.TextButton(Tr("실험 열기", "Open experiment"), () => lab.OpenSession(sessionId), G.NewWindow);
            open.Margin = new Thickness(0, 0, 6, 6);
            buttons.Children.Add(open);
        }
        if (task.Status == AiTaskStatus.Running && lab.CanStop)
        {
            var stop = BoardDockPanel.TextButton(Tr("중지", "Stop"), () =>
            {
                lab.StopSession(sessionId);
                Flash(Tr("실험을 멈추는 중입니다.", "Stopping the experiment."));
            }, G.Stop);
            stop.Margin = new Thickness(0, 0, 6, 6);
            buttons.Children.Add(stop);
        }
        if (buttons.Children.Count > 0) Add(buttons);
    }

    /// Cards an AI task names, each a chip that brings its card into sight.
    private void CardChips(string title, List<string> ids)
    {
        var cards = ids.Select(state.FindLiveItem).OfType<BoardItem>().ToList();
        if (cards.Count == 0) return;
        Add(BoardDockPanel.Section(title, Tr($"{cards.Count}개", $"{cards.Count}")));
        var wrap = new WrapPanel();
        foreach (var card in cards)
        {
            string cardId = card.Id;
            string label = BoardDockPanel.CardLabel(card);
            var chip = new SmoothBorder
            {
                Child = Theme.T(label, 11.5, Theme.P.Text, Theme.Medium),
                Height = 26,
                MaxWidth = BoardDockPanel.ContentWidth,
                Padding = new Thickness(9, 0, 9, 0),
                CornerRadius = Radii.Control(7, 26),
                Margin = new Thickness(0, 0, 6, 6),
                Cursor = Cursors.Hand,
                ToolTip = BoardDockPanel.KindLabel(card.Kind),
            };
            ButtonLook.Apply(chip);
            AutomationProperties.SetName(chip, Tr($"{label} 카드로 이동", $"Go to the card {label}"));
            chip.MouseLeftButtonUp += (_, e) =>
            {
                state.RequestFocusItem(cardId);
                e.Handled = true;
            };
            wrap.Children.Add(chip);
        }
        Add(wrap);
    }
}
