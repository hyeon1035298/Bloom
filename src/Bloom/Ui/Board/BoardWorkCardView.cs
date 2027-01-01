using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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

/// The work card (작업 카드) beside the selection (BoardWorkCardFloat holds it): with one card, what every card has
/// (고정, 복제, 순서, 삭제) and the controls of its kind; with several, only what they share. Every change goes out as
/// ops through BoardUiState, a drag or a run of typing as one undo step. The colour token's controls are in
/// BoardWorkCardView.Color.cs.
internal sealed partial class BoardWorkCardView : Border, IDisposable
{
    /// What a row's slider (LevelSlider) leaves of the card's width.
    private const double LabelWidth = 76;

    /// The words of rows and notes.
    private const double WordSize = TextSize.Aside;

    private const int TextCommitMs = 350;
    private const int FlashMs = 2600;
    private const int MaxFontRows = 60;
    private const int MaxMissingShown = 12;

    private static IReadOnlyList<string>? fontFamilies;

    private readonly BoardUiState state;
    private readonly IBoardImageProvider pictures;
    private readonly PickerMenu fontMenu = new(BoardPanelKit.ContentWidth);
    private readonly StackPanel body = new() { Margin = new Thickness(BoardPanelKit.Inset, 14, BoardPanelKit.Inset, 20) };
    private readonly ScrollViewer scroll;
    private readonly TextBlock flash;
    private readonly DispatcherTimer flashTimer;
    private readonly List<Action> flushers = new();
    private BoardCanvasColors colors = BoardCanvasColors.FromTheme();
    private Action? refreshLive;
    private Action? nameHead; // the card's name at the head, as it is now
    private SmoothBorder? deleteButton;
    private string? shownId;
    private bool active, stale = true, applying, converting, disposed;

    public BoardWorkCardView(BoardUiState state, IBoardImageProvider pictures)
    {
        ArgumentNullException.ThrowIfNull(state);
        this.state = state;
        this.pictures = pictures;
        scroll = new ScrollViewer
        {
            Content = body,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Template = Launcher.ThinScroll(),
            Focusable = false,
        };
        flash = BoardPanelKit.Wrapped("", WordSize, Theme.P.TextDim);
        flash.Margin = new Thickness(BoardPanelKit.Inset, 8, BoardPanelKit.Inset, 10);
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
        fontMenu.Close();
        flushers.Clear();
        refreshLive = nameHead = null;
    }

    /// ↑↓ Enter Esc go to the list of fonts while it is open.
    protected override void OnPreviewKeyDown(KeyEventArgs e)
    {
        base.OnPreviewKeyDown(e);
        if (fontMenu.IsOpen && e.Key is Key.Up or Key.Down or Key.Enter or Key.Escape or Key.Tab) e.Handled = fontMenu.HandleKey(e.Key);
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
        if (shownId is not null && state.FindLiveItem(shownId) is { } live && (IsKeyboardFocusWithin || IsMouseCaptureWithin))
        {
            stale = true;
            if (deleteButton is not null) BoardPanelKit.SetEnabled(deleteButton, !live.Locked);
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
        flash.Foreground = problem ? Theme.P.Text : Theme.P.TextDim;
        flash.Visibility = Visibility.Visible;
        flashTimer.Stop();
        flashTimer.Start();
    }

    private void CopyText(string text, string done) => Flash(Launch.Copied(Launch.Copy(text), done));

    // ── changing the board ──────────────────────────────────────────────────────────────────────

    /// Typing not yet sent (each text box waits TextCommitMs after the last key) goes out now.
    internal void Flush()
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
            Flash(Tr("변경 내용을 저장하지 못했습니다. 다시 시도하세요.", "Could not save the change. Please try again."), true);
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
        if (state.FindLiveItem(itemId) is null || !Commit(ops)) return;
        nameHead?.Invoke();
        refreshLive?.Invoke();
    }

    private BoardOpFactory Ops => state.Session.Ops;

    // ── building ────────────────────────────────────────────────────────────────────────────────

    private void Add(UIElement element) => body.Children.Add(element);

    private void Rebuild()
    {
        if (disposed) return;
        Flush();
        KeptFocus.Through(body, Build);
    }

    private void Build()
    {
        flushers.Clear();
        stale = false;
        refreshLive = nameHead = null;
        deleteButton = null;
        fontMenu.Close();
        body.Children.Clear();

        var selected = new List<BoardItem>();
        foreach (string id in state.SelectedItemIds)
            if (state.FindLiveItem(id) is { } live) selected.Add(live);

        if (selected.Count == 0)
        {
            Forget(null); // nothing to show: the card is gone from the board meanwhile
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
            case BoardItemKind.Ui:
                BuildUi(item);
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
        var tile = new SmoothBorder { Width = 36, Height = 36, CornerRadius = Radii.Row, VerticalAlignment = VerticalAlignment.Top };
        switch (item.Kind)
        {
            case BoardItemKind.ColorToken:
                tile.Background = BoardPanelKit.Frozen(SeedOf(item.ColorToken ?? new BoardColorToken()));
                break;
            case BoardItemKind.Sticky:
                tile.Background = BoardPanelKit.Frozen(BoardInks.Tint(item.Sticky?.ColorSlot ?? StickyColor.Amber));
                break;
            case BoardItemKind.AiTask:
                tile.Background = Theme.P.Tile;
                tile.Child = Theme.Sparkle(16, Theme.P.TileFg);
                break;
            default:
                tile.Background = Theme.P.Tile;
                tile.Child = Theme.Glyph(BoardCardGlyph.Of(item.Kind), 15, Theme.P.TileFg);
                break;
        }

        var title = Theme.T("", 14, Theme.P.Text, Theme.Semi);
        var under = Theme.T("", WordSize, Theme.P.TextDim, Theme.Regular);
        under.Margin = new Thickness(0, 2, 0, 0);
        var words = new StackPanel { Margin = new Thickness(11, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(title);
        words.Children.Add(under);
        nameHead = () =>
        {
            if (state.FindLiveItem(item.Id) is not { } now) return;
            // a card with no words of its own is called by its kind already
            string kind = BoardPanelKit.KindLabel(now.Kind), name = BoardOutlineLine.Card(now).Title;
            string? frame = now.FrameId is { } frameId ? state.Doc.Frames.Find(f => f.Id == frameId)?.Title : null;
            title.Text = name;
            under.Text = string.Join(", ", new[] { name == kind ? null : kind, frame?.Trim() }.Where(w => !string.IsNullOrEmpty(w)));
            under.Visibility = under.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
        };
        nameHead();

        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(tile);
        Grid.SetColumn(words, 1);
        row.Children.Add(words);
        Add(row);
    }

    /// What every card has: 고정, 복제, the order, 삭제. For several cards at once too.
    private void CommonRow(IReadOnlyList<BoardItem> targets)
    {
        bool locked = targets.All(t => t.Locked);
        var pin = BoardPanelKit.ToggleChip(Tr("고정", "Pin"), locked, () => SetLocked(targets, !locked), G.Pin);
        if (locked) pin.ToolTip = Tr("고정 해제", "Unpin");
        pin.HorizontalAlignment = HorizontalAlignment.Left;

        var tools = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        // an AI task card stands for one run: a copy of it would stand for none
        if (targets.All(t => t.Kind != BoardItemKind.AiTask))
            tools.Children.Add(BoardPanelKit.IconButton(G.Copy, Tr("복제", "Duplicate"), () => Duplicate(targets)));
        tools.Children.Add(BoardPanelKit.IconButton(G.Up, Tr("맨 앞으로", "Bring to front"), () => Reorder(targets, front: true)));
        tools.Children.Add(BoardPanelKit.IconButton(G.Down, Tr("맨 뒤로", "Send to back"), () => Reorder(targets, front: false)));
        deleteButton = BoardPanelKit.IconButton(G.Delete, Tr("삭제", "Delete"), () => Delete(targets), ink: Theme.P.Danger);
        BoardPanelKit.SetEnabled(deleteButton, !locked);
        tools.Children.Add(deleteButton);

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
            var copy = BoardItemCopy.Of(target, now);
            copy.X += Offset;
            copy.Y += Offset;
            copy.Z = z++;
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
        Flush();
        var ops = BoardDeletes.Cards(state.Doc, Ops, targets.Select(t => t.Id), BoardOpFactory.NewBatchId());
        if (Commit(ops)) state.ClearSelection();
    }

    // ── several selected ────────────────────────────────────────────────────────────────────────

    private void BuildSeveral(List<BoardItem> selected)
    {
        Add(Theme.T(Tr($"카드 {selected.Count}개 선택", $"{selected.Count} cards selected"), 14, Theme.P.Text, Theme.Semi));
        var kinds = selected.GroupBy(i => i.Kind).Select(g => BoardPanelKit.KindLabel(g.Key) + " " + g.Count().ToString(CultureInfo.CurrentCulture));
        var under = BoardPanelKit.Wrapped(string.Join(", ", kinds), WordSize, Theme.P.TextDim);
        under.Margin = new Thickness(0, 3, 0, 0);
        Add(under);
        CommonRow(selected);
        if (BoardCompares.Chosen(state) is (var a, var b))
        {
            var combine = BoardPanelKit.TextButton(Tr("비교 카드로 합치기", "Combine into a compare card"), () => BoardCompares.Combine(state, a, b), BoardCardGlyph.Of(BoardItemKind.Compare));
            combine.Margin = new Thickness(0, 14, 0, 0);
            Add(combine);
        }
        var hint = BoardPanelKit.Wrapped(Tr("카드 하나를 선택하면 종류에 맞는 설정이 표시됩니다.", "Select a single card to see the settings of its kind."), WordSize, Theme.P.TextDim, keepWords: true);
        hint.Margin = new Thickness(0, 14, 0, 0);
        Add(hint);
    }

    // ── shared rows ─────────────────────────────────────────────────────────────────────────────

    private static Grid Labeled(string label, FrameworkElement control, double labelWidth = LabelWidth)
    {
        var row = new Grid { Margin = new Thickness(0, 0, 0, 6) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(labelWidth) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.Children.Add(Theme.T(label, WordSize, Theme.P.TextDim, Theme.Regular));
        AutomationProperties.SetName(control, label);
        if (control is LevelSlider slider) slider.TakeKeyboard();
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
        row.Children.Add(Theme.T(key, WordSize, Theme.P.TextDim, Theme.Regular));
        var words = Theme.T(value, WordSize, Theme.P.Text, Theme.Regular);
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
        var box = BoardPanelKit.TextInput(value, multiline);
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

        Add(BoardPanelKit.Section(Tr("이름", "Name")));
        var name = BoundText(id, image.Caption ?? "", false, 200, (text, batch) => Ops.SetField(id, "image.caption", text.Trim().Length == 0 ? null : text.Trim(), batch));
        AutomationProperties.SetName(name, Tr("이름", "Name"));
        Add(BoardPanelKit.Well(name));

        Add(BoardPanelKit.Section(Tr("원본", "Original")));
        Add(KeyValue(Tr("크기", "Size"), image.OriginalWidth > 0 && image.OriginalHeight > 0
            ? $"{image.OriginalWidth} × {image.OriginalHeight} px"
            : Tr("알 수 없음", "Unknown")));
        Add(KeyValue(Tr("형식", "Format"), (string.IsNullOrEmpty(image.Extension) ? "png" : image.Extension).ToUpperInvariant()));
        Add(KeyValue(Tr("올린 사람", "Added by"), string.IsNullOrWhiteSpace(image.AddedBy) ? state.LocalNick : image.AddedBy));

        Add(BoardPanelKit.Section(Tr("보기 필터", "View filter"), Tr("원본은 그대로", "The original is kept")));
        var filters = new WrapPanel();
        foreach (var (filter, label, tip) in BoardImageFilters.All())
        {
            var picked = filter;
            var chip = BoardPanelKit.ToggleChip(label, image.Filter == filter, () => Apply([Ops.SetField(id, "image.filter", picked, BoardOpFactory.NewBatchId())]));
            if (tip != label) chip.ToolTip = tip;
            chip.Margin = new Thickness(0, 0, 6, 6);
            filters.Children.Add(chip);
        }
        Add(filters);

        var palette = image.PaletteHex.Select(h => ColorBook.Parse(h)).OfType<Color>().Take(12).ToList();
        if (palette.Count > 0)
        {
            Add(BoardPanelKit.Section(Tr("추출 팔레트", "Extracted palette"), Tr("눌러서 HEX 복사", "Click to copy HEX")));
            Add(Swatches(palette));
            var make = BoardPanelKit.TextButton(Tr("컬러 토큰 카드 만들기", "Make a color token card"), () => TokenFromPalette(item, palette), G.Palette);
            make.Margin = new Thickness(0, 4, 0, 0);
            Add(make);
        }

        if (BoardPanelKit.WebLink(BoardMcpBackend.SourceUrlOf(state.Doc, id)) is { } link)
        {
            Add(BoardPanelKit.Section(Tr("출처", "Source")));
            Add(LinkChip(link));
        }
    }

    /// Colours with their codes; pressing one copies its code.
    private WrapPanel Swatches(IEnumerable<Color> colours)
    {
        const double Gap = 6;
        var wrap = new WrapPanel { Margin = new Thickness(0, 0, -Gap, 0) }; // the last one's gap is not the row's: three fit
        foreach (Color color in colours)
        {
            string hex = ColorBook.Hex(color);
            var swatch = SwatchButton(color, hex, () => CopyText(hex, Tr($"{hex} 복사 완료", $"{hex} copied")));
            swatch.Margin = new Thickness(0, 0, Gap, Gap);
            wrap.Children.Add(swatch);
        }
        return wrap;
    }

    /// A colour and its code, as a button.
    private static SmoothBorder SwatchButton(Color color, string hex, Action click)
    {
        var dot = new Border { Width = 14, Height = 14, CornerRadius = new CornerRadius(4), Background = BoardPanelKit.Frozen(color), Margin = new Thickness(0, 0, 6, 0) };
        var code = Theme.T(hex, 12, Theme.P.Text, Theme.Regular, false);
        code.FontFamily = Theme.Mono;
        var both = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        both.Children.Add(dot);
        both.Children.Add(code);
        var b = BoardPanelKit.Chip(both, click);
        b.Padding = new Thickness(7, 0, 9, 0);
        b.ToolTip = Tr($"{hex} 복사", $"Copy {hex}");
        AutomationProperties.SetName(b, Tr($"{hex} 복사", $"Copy {hex}"));
        return b;
    }

    /// A source link as a chip: the site's name, the whole address in its tooltip; a click opens it in the browser.
    private static SmoothBorder LinkChip(Uri link)
    {
        var icon = Theme.Glyph(G.Link, 12, Theme.P.TextDim);
        icon.Margin = new Thickness(0, 0, 6, 0);
        var both = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        both.Children.Add(icon);
        both.Children.Add(Theme.T(link.Host, WordSize, Theme.P.Text, Theme.Regular));
        var chip = BoardPanelKit.Chip(both, () => BoardPanelKit.OpenLink(link));
        chip.MaxWidth = BoardPanelKit.ContentWidth;
        chip.ToolTip = link.AbsoluteUri;
        AutomationProperties.SetName(chip, Tr($"출처 열기 ({link.Host})", $"Open source: {link.Host}"));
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
        if (Commit([Ops.UpsertItem(card, BoardOpFactory.NewBatchId())])) state.SetSelection([card.Id], card.Id);
    }

    // ── 비교 ────────────────────────────────────────────────────────────────────────────────────

    private void BuildCompare(BoardItem item)
    {
        const string SplitKey = "split", DiffKey = "diff";
        var compare = item.Compare ?? new BoardCompare();
        string id = item.Id;
        BoardCompare Now() => state.FindLiveItem(id)?.Compare ?? compare;

        Add(BoardPanelKit.Section(Tr("이미지", "Image")));
        var first = PicturePlace(id, 'A', () => (Now().AssetHashA, Now().ExtensionA));
        var second = PicturePlace(id, 'B', () => (Now().AssetHashB, Now().ExtensionB));
        var swap = BoardPanelKit.IconButton(G.Sync, Tr("A와 B 바꾸기", "Swap A and B"), () =>
        {
            string batch = BoardOpFactory.NewBatchId();
            var now = Now();
            Apply(
            [
                Ops.SetField(id, "compare.assetHashA", now.AssetHashB, batch),
                Ops.SetField(id, "compare.extensionA", now.ExtensionB, batch),
                Ops.SetField(id, "compare.assetHashB", now.AssetHashA, batch),
                Ops.SetField(id, "compare.extensionB", now.ExtensionA, batch),
            ]);
        });
        swap.Margin = new Thickness(6, 0, 6, 0);
        var places = new StackPanel { Orientation = Orientation.Horizontal };
        places.Children.Add(first);
        places.Children.Add(swap);
        places.Children.Add(second);
        Add(places);
        refreshLive = () =>
        {
            first.Refresh();
            second.Refresh();
        };

        Add(BoardPanelKit.Section(Tr("보기 방식", "View")));
        var mode = new Segmented(new (string value, string label)[] { (SplitKey, Tr("나란히", "Side by side")), (DiffKey, Tr("차이", "Difference")) }, compare.Mode == CompareMode.Diff ? DiffKey : SplitKey);
        mode.Fill();
        mode.Picked += key => Apply([Ops.SetField(id, "compare.mode", key == DiffKey ? CompareMode.Diff : CompareMode.Split, BoardOpFactory.NewBatchId())]);
        Add(mode);

        if (compare.Mode == CompareMode.Diff) return; // there is no line to move
        Add(BoardPanelKit.Section(Tr("분할 위치", "Split position")));
        int percent = (int)Math.Round(Math.Clamp(compare.SplitRatio, 0, 1) * 100);
        var ratio = BoundSlider(id, percent, 0, 100, v => v.ToString(CultureInfo.CurrentCulture) + "%", (v, batch) => Ops.SetField(id, "compare.splitRatio", v / 100.0, batch));
        Add(Labeled(Tr("A 쪽", "A side"), ratio));
    }

    /// One of a 비교 card's two places; `now` tells which picture is in it.
    private BoardPicturePlace PicturePlace(string id, char side, Func<(string Hash, string Extension)> now)
    {
        void Put(BoardPaste.Content content) => BoardCompares.Put(state, id, side, content);
        void Pick()
        {
            if (BoardCardMaker.AskPictures(several: false) is { Count: > 0 } files) Put(new BoardPaste.Content(null, files, null));
        }
        ImageSource? Find(int width, Action decoded)
        {
            var (hash, extension) = now();
            return hash.Length > 0 ? pictures.GetImage(state.BoardDir, hash, extension, width, decoded) : null;
        }
        return new BoardPicturePlace(side, Pick, Put, Find);
    }

    // ── 글꼴 견본 ───────────────────────────────────────────────────────────────────────────────

    private void BuildTypo(BoardItem item)
    {
        var typo = item.Typo ?? new BoardTypo();
        string id = item.Id;
        bool boardFont = BoardAssets.IsSha256(typo.AssetHash);

        Add(BoardPanelKit.Section(Tr("글꼴", "Font"), boardFont ? Tr("보드에 담긴 글꼴 파일", "A font file kept in the board") : Tr("설치된 글꼴", "Installed font")));
        var family = BoundText(id, typo.FontFamily ?? "", false, 80, (text, batch) =>
            Ops.SetField(id, "typo.fontFamily", text.Trim().Length == 0 ? null : text.Trim(), batch));
        var familyWell = BoardPanelKit.Well(family);
        var pick = BoardPanelKit.IconButton(G.ChevronDown, Tr("설치된 글꼴에서 고르기", "Pick from installed fonts"), () => OpenFontList(family, familyWell), glyphSize: 10);
        pick.Margin = new Thickness(6, 0, 0, 0);
        var familyRow = new Grid();
        familyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        familyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        familyRow.Children.Add(familyWell);
        Grid.SetColumn(pick, 1);
        familyRow.Children.Add(pick);
        Add(familyRow);

        Add(BoardPanelKit.Section(Tr("견본 문장", "Sample text")));
        var sample = BoundText(id, typo.SampleText, true, 2000, (text, batch) => Ops.SetField(id, "typo.sampleText", text, batch));
        sample.MinHeight = 54;
        sample.MaxHeight = 140;
        sample.VerticalAlignment = VerticalAlignment.Top;
        Add(BoardPanelKit.Well(sample, multiline: true));

        Add(BoardPanelKit.Section(Tr("값", "Values")));
        Add(Labeled(Tr("크기", "Size"), BoundSlider(id, (int)Math.Round(typo.FontSize), 6, 200, v => v.ToString(CultureInfo.CurrentCulture) + "px",
            (v, batch) => Ops.SetField(id, "typo.fontSize", (double)v, batch))));
        Add(Labeled(Tr("줄 높이", "Line height"), BoundSlider(id, (int)Math.Round(typo.LineHeight * 100), 60, 300, v => (v / 100.0).ToString("0.00", CultureInfo.CurrentCulture),
            (v, batch) => Ops.SetField(id, "typo.lineHeight", v / 100.0, batch))));
        Add(Labeled(Tr("자간", "Letter spacing"), BoundSlider(id, (int)Math.Round(typo.LetterSpacing), -20, 60, v => v.ToString(CultureInfo.CurrentCulture) + "px",
            (v, batch) => Ops.SetField(id, "typo.letterSpacing", (double)v, batch))));

        Add(BoardPanelKit.Section(Tr("빠진 글자 검사", "Missing glyphs")));
        var note = BoardPanelKit.Wrapped("", WordSize, Theme.P.TextDim);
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

    /// The installed fonts under the family field, narrowed to what is typed in it. The field has the keyboard meanwhile,
    /// and the list takes its arrows and Enter from it.
    private void OpenFontList(TextBox family, FrameworkElement under)
    {
        if (fontMenu.IsOpen)
        {
            fontMenu.Close();
            return;
        }
        fontFamilies ??= TypoInspect.ListSystemFontFamilies();
        string typed = family.Text.Trim();
        var matches = fontFamilies.Where(f => typed.Length == 0 || f.Contains(typed, StringComparison.OrdinalIgnoreCase)).Take(MaxFontRows).ToList();
        // a whole name typed in matches itself alone: the list then shows every font
        if (matches.Count <= 1) matches = fontFamilies.Take(MaxFontRows).ToList();
        Keyboard.Focus(family);
        fontMenu.Open([.. matches.Select(name => new PickerItem(name, Checked: string.Equals(name, typed, StringComparison.OrdinalIgnoreCase), Run: () =>
        {
            family.Text = name;
            Flush();
        }))], under, above: false);
    }

    /// Which characters of the sample the card's font cannot draw, as a line and its colour.
    private (string text, Brush ink) GlyphNote(BoardTypo typo)
    {
        Brush warn = BoardPanelKit.Frozen(colors.Warn), ok = BoardPanelKit.Frozen(colors.Ok);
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
            return (Tr("글꼴을 읽지 못했습니다. 글꼴 파일을 확인하세요.", "Could not read the font. Please check the font file."), warn);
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

        Add(BoardPanelKit.Section(Tr("파일", "File")));
        Add(KeyValue(Tr("이름", "Name"), string.IsNullOrWhiteSpace(pin.FileName) ? Tr("이름 없음", "No name") : pin.FileName));
        Add(KeyValue(Tr("형식", "Format"), string.IsNullOrEmpty(pin.Extension) ? Tr("알 수 없음", "Unknown") : pin.Extension.ToUpperInvariant()));
        Add(KeyValue(Tr("크기", "Size"), BoardPanelKit.BytesLabel(pin.Bytes)));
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

        Add(BoardPanelKit.Section(Tr("보관", "Storage")));
        var badge = embedded
            ? BoardPanelKit.Pill(Tr("보드에 내장", "Kept in the board"), Theme.P.Text, Theme.P.Btn)
            : BoardPanelKit.Pill(Tr("로컬 전용", "This PC only"), Theme.P.TextDim, Theme.P.Btn);
        Add(badge);
        var about = BoardPanelKit.Wrapped(embedded
            ? Tr("파일이 보드 안에 복사되어 있어 공유한 사람도 내려받을 수 있습니다.", "The file is copied into the board, so people it is shared with can download it.")
            : Tr("파일은 이 PC의 원래 위치에 남고 보드에는 위치만 기록됩니다.", "The file stays where it is on this PC, and the board only keeps its location."),
            WordSize, Theme.P.TextDim, keepWords: true);
        about.Margin = new Thickness(0, 8, 0, 0);
        Add(about);

        var buttons = new WrapPanel { Margin = new Thickness(0, 10, 0, 0) };
        var target = embedded ? FilePinStorageMode.LocalPath : FilePinStorageMode.Embedded;
        var convert = BoardPanelKit.TextButton(embedded ? Tr("로컬 전용으로 바꾸기", "Keep on this PC only") : Tr("보드에 내장하기", "Copy into the board"), () => ConvertPin(item, target), G.Sync);
        convert.Margin = new Thickness(0, 0, 6, 6);
        buttons.Children.Add(convert);
        if (hasLocal && pin.LocalPath is { } path)
        {
            var reveal = BoardPanelKit.TextButton(Tr("폴더에서 보기", "Show in folder"), () => Launch.Reveal(path), G.Folder);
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
            Flash(Tr("원본 파일을 찾을 수 없습니다. 파일 위치를 확인하세요.", "The original file was not found. Please check where it is."), true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            Log.Error("board file pin", e);
            Flash(Tr("파일 보관 방식을 바꾸지 못했습니다. 다시 시도하세요.", "Could not change how the file is kept. Please try again."), true);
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

        Add(BoardPanelKit.Section(Tr("제목", "Title")));
        var title = BoundText(id, markdown.Title, false, 200, (text, batch) => Ops.SetField(id, "markdown.title", text, batch));
        Add(BoardPanelKit.Well(title));

        long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        if (state.ActiveLeases.TryGetValue(id, out var lease) && lease.IsHeld(nowMs) && lease.ActorId != state.Manager.ActorId)
        {
            var busy = BoardPanelKit.Pill(Tr($"{lease.Nickname} 님이 편집 중", $"{lease.Nickname} is editing"), BoardPanelKit.Frozen(colors.Warn), Theme.P.Btn);
            busy.Margin = new Thickness(0, 8, 0, 0);
            Add(busy);
        }

        var open = BoardPanelKit.TextButton(Tr("문서 보기에서 열기", "Open in document view"), () =>
        {
            Flush();
            state.RequestOpenInDocView(id);
        }, G.View, ButtonTone.Accent);
        open.Margin = new Thickness(0, 12, 0, 0);
        Add(open);

        Add(BoardPanelKit.Section(Tr("연결된 .md 파일", "Linked .md file")));
        if (markdown.LinkedMdPath is not { Length: > 0 } path)
        {
            Add(BoardPanelKit.Wrapped(Tr("연결된 파일 없음. 내용은 보드에만 저장됩니다.", "No linked file. The text is kept in the board only."), WordSize, Theme.P.TextDim, keepWords: true));
            return;
        }
        bool there = File.Exists(path);
        Add(KeyValue(Tr("파일", "File"), System.IO.Path.GetFileName(path)));
        var status = there
            ? BoardPanelKit.Pill(Tr("연결됨", "Linked"), BoardPanelKit.Frozen(colors.Ok), Theme.P.Btn)
            : BoardPanelKit.Pill(Tr("파일을 찾을 수 없음", "File not found"), BoardPanelKit.Frozen(colors.Warn), Theme.P.Btn);
        Add(status);
        if (there)
        {
            var reveal = BoardPanelKit.TextButton(Tr("폴더에서 보기", "Show in folder"), () => Launch.Reveal(path), G.Folder);
            reveal.Margin = new Thickness(0, 10, 0, 0);
            Add(reveal);
        }
    }

    // ── 포스트잇 ────────────────────────────────────────────────────────────────────────────────

    private void BuildSticky(BoardItem item)
    {
        const double SlotSide = 32;
        var sticky = item.Sticky ?? new BoardSticky();
        string id = item.Id;

        Add(BoardPanelKit.Section(Tr("색", "Color")));
        var slots = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (slot, name) in BoardInks.Stickies())
        {
            var picked = slot;
            bool on = sticky.ColorSlot == slot;
            var cell = new InvokeBorder(() =>
            {
                state.ActiveStickyColor = picked;
                Apply([Ops.SetField(id, "sticky.colorSlot", picked, BoardOpFactory.NewBatchId())]);
            })
            {
                Width = SlotSide,
                Height = SlotSide,
                Role = () => Radii.Row,
                Margin = new Thickness(0, 0, 4, 0),
                Child = BoardColourDot.Of(BoardPanelKit.Frozen(BoardInks.Tint(slot)), on),
                ToolTip = name,
                IsOn = () => on,
            };
            AutomationProperties.SetName(cell, name);
            AutomationProperties.SetItemStatus(cell, on ? Tr("선택됨", "Selected") : "");
            cell.TakePointer(plane: true);
            cell.TakeKeyboard();
            slots.Children.Add(cell);
        }
        Add(slots);

        Add(BoardPanelKit.Section(Tr("내용", "Text")));
        var text = BoundText(id, sticky.Text, true, 4000, (value, batch) => Ops.SetField(id, "sticky.text", value, batch));
        text.MinHeight = 96;
        text.MaxHeight = 260;
        text.VerticalAlignment = VerticalAlignment.Top;
        Add(BoardPanelKit.Well(text, multiline: true));
    }

    // ── AI 작업 ─────────────────────────────────────────────────────────────────────────────────

    private void BuildAiTask(BoardItem item)
    {
        var task = item.AiTask ?? new BoardAiTask();
        string source = task.SourceKind switch
        {
            AiTaskSource.Lab => Tr("디자인 실험실", "Design lab"),
            AiTaskSource.ExternalThread => Tr("외부 스레드", "External thread"),
            _ => Tr("AI 채팅", "AI chat"),
        };

        Add(BoardPanelKit.Section(Tr("상태", "Status"), source));
        var statusRow = new StackPanel { Orientation = Orientation.Horizontal };
        var dot = new Ellipse { Width = 6, Height = 6, Fill = BoardPanelKit.Frozen(BoardTaskState.Tint(task.Status, colors)), Margin = new Thickness(0, 0, 7, 0), VerticalAlignment = VerticalAlignment.Center };
        statusRow.Children.Add(dot);
        statusRow.Children.Add(Theme.T(BoardTaskState.Word(task.Status), 14, Theme.P.Text, Theme.Regular));
        Add(statusRow);

        if (task.Status == AiTaskStatus.Running && state.Manager.Ai.ActiveOn(state.BoardId) is { } run && run.TaskItemId == item.Id)
        {
            string runId = run.RunId;
            var stop = BoardPanelKit.TextButton(Tr("중지", "Stop"), () =>
            {
                bool stopped = state.Manager.Ai.Stop(runId);
                Flash(stopped ? Tr("AI 작업을 중지하는 중입니다.", "Stopping the AI task.") : Tr("이미 끝난 작업입니다.", "The task has already ended."));
            }, G.Stop);
            stop.Margin = new Thickness(0, 10, 0, 0);
            Add(stop);
        }
        if (task.SourceKind == AiTaskSource.Lab && task.LabSessionId is { Length: > 0 } sessionId) LabButtons(task, sessionId);

        Add(BoardPanelKit.Section(Tr("요약", "Summary")));
        Add(BoardPanelKit.Wrapped(string.IsNullOrWhiteSpace(task.Summary) ? Tr("요약이 아직 없습니다.", "No summary yet.") : task.Summary, WordSize, Theme.P.TextDim));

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
            var open = BoardPanelKit.TextButton(Tr("작업 열기", "Open job"), () => lab.OpenSession(sessionId), G.NewWindow);
            open.Margin = new Thickness(0, 0, 6, 6);
            buttons.Children.Add(open);
        }
        if (task.Status == AiTaskStatus.Running && lab.CanStop)
        {
            var stop = BoardPanelKit.TextButton(Tr("중지", "Stop"), () =>
            {
                lab.StopSession(sessionId);
                Flash(Tr("작업을 멈추는 중입니다.", "Stopping the job."));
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
        Add(BoardPanelKit.Section(title, Tr($"{cards.Count}개", $"{cards.Count}")));
        var wrap = new WrapPanel();
        foreach (var card in cards)
        {
            string cardId = card.Id;
            string label = BoardOutlineLine.Card(card).Title;
            var chip = BoardPanelKit.Chip(Theme.Label(label, WordSize, Theme.P.Text, ellipsis: true, inBorder: true), () => state.RequestFocusItem(cardId));
            chip.MaxWidth = BoardPanelKit.ContentWidth;
            chip.Padding = new Thickness(10, 0, 10, 0);
            chip.Margin = new Thickness(0, 0, 6, 6);
            chip.ToolTip = BoardPanelKit.KindLabel(card.Kind);
            AutomationProperties.SetName(chip, Tr($"{label} 카드로 이동", $"Go to the card {label}"));
            wrap.Children.Add(chip);
        }
        Add(wrap);
    }
}
