using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.Core;

namespace Bloom.Ui.Board;

/// A board in the window's list: its small picture, its name and under it when it last changed and how many cards it
/// has. 더보기 shows under the pointer and with the keyboard; the name can be typed over in place.
internal sealed class BoardListRow
{
    /// A row's height in a side of full width and in a narrow one.
    public const double Tall = 92, Short = 68;

    /// How wide the picture is shown in a side of full width.
    public const double ThumbWidth = 120;

    private const char MoreGlyph = '\uE712';
    private const double ThumbHeight = 77, SmallThumbWidth = 80, SmallThumbHeight = 51;

    private const double Lead = 8, TextGap = 12, MoreSide = 28, BoxHeight = 30;

    /// The name over the line under it, in the middle of the row.
    private const double NameSize = TextSize.Row, NameLine = 20, SubSize = TextSize.Aside, SubLine = 18, LineGap = 2;

    /// How far the name's box reaches out to the left of the name, so the letters stay where they were.
    private const double BoxPad = 8;

    private readonly SmoothBorder thumb;
    private readonly TextBlock title;
    private readonly TextBlock when;
    private readonly TextBlock count;
    private readonly StackPanel words;
    private readonly SmoothBorder more;
    private readonly BoardSideRow face;
    private readonly Action<BoardListRow, string> renamed;
    private SmoothBorder? nameBox;
    private Action? endNaming;
    private (long UpdatedAt, BoardCanvasColors Colors, int Pixels)? pictured;

    /// `openMenu` gets the element the menu opens under, null for a right-click (at the pointer).
    public BoardListRow(BoardIndexEntry entry, Action<BoardListRow> open, Action<BoardListRow, FrameworkElement?> openMenu, Action<BoardListRow, string> renamed)
    {
        Entry = entry;
        this.renamed = renamed;

        thumb = new SmoothBorder
        {
            Role = () => Radii.Row,
            VerticalAlignment = VerticalAlignment.Center,
            BorderBrush = Theme.P.Line,
            // where the side has the board's own ground, only a line tells where the picture ends
            Look = b => b.BorderThickness = new Thickness(StyleForm.Now.Bands.Lines ? 1 : 0),
        };
        title = TutorialParts.Lines(Theme.T("", NameSize, Theme.P.Text), NameLine);
        when = TutorialParts.Lines(Theme.T("", SubSize, Theme.P.TextFaint), SubLine);
        count = TutorialParts.Lines(Theme.T("", SubSize, Theme.P.TextFaint), SubLine);
        count.Margin = new Thickness(10, 0, 0, 0);
        var sub = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, LineGap, 0, 0) };
        sub.Children.Add(when);
        sub.Children.Add(count);
        words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(TextGap, 0, 0, 0) };
        words.Children.Add(title);
        words.Children.Add(sub);

        Action menu = () => openMenu(this, more);
        more = BoardPanelKit.IconButton(MoreGlyph, Tr("더보기", "More"), menu, MoreSide);
        more.HorizontalAlignment = HorizontalAlignment.Right;
        more.VerticalAlignment = VerticalAlignment.Top;

        var inside = new Grid();
        inside.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        inside.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(words, 1);
        Grid.SetColumn(more, 1);
        inside.Children.Add(thumb);
        inside.Children.Add(words);
        inside.Children.Add(more);

        face = new BoardSideRow(() =>
        {
            if (nameBox is null) open(this);
        }, inside)
        { Padding = new Thickness(Lead, 0, Lead, 0) };
        face.LitChanged += SyncMore;
        face.MouseRightButtonUp += (_, e) =>
        {
            openMenu(this, null);
            e.Handled = true;
        };
        face.KeyDown += (_, e) =>
        {
            if (!face.IsKeyboardFocused) return; // from the name's box or 더보기: theirs
            if (e.Key == Key.F2) BeginRename();
            else if (e.Key == Key.Apps || (e.Key == Key.System && e.SystemKey == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift)) menu();
            else return;
            e.Handled = true;
        };
        SetNarrow(false);
        Update(entry, false);
        SyncMore();
    }

    public SmoothBorder Face => face;

    public BoardIndexEntry Entry { get; private set; }

    /// The board's picture as the row shows it; null before it came.
    public ImageSource? Picture => (thumb.Background as ImageBrush)?.ImageSource;

    public void Update(BoardIndexEntry entry, bool shown)
    {
        Entry = entry;
        string name = NameOf(entry);
        title.Text = name;
        title.FontWeight = shown ? Theme.Semi : Theme.Regular;
        face.ToolTip = name;
        when.Text = Ago(entry.UpdatedAt);
        count.Text = entry.ItemCount == 0
            ? Tr("카드 없음", "No cards")
            : entry.ItemCount == 1 ? Tr("카드 1개", "1 card") : Tr($"카드 {entry.ItemCount}개", $"{entry.ItemCount} cards");
        AutomationProperties.SetName(face, name);
        face.Chosen = shown;
    }

    /// The row is in sight: its picture is asked for, once for each state of the board, theme and width in pixels.
    public void ShowPicture(int pixels, BoardCanvasColors colors, Action<BoardIndexEntry, Action<ImageSource>> load)
    {
        var want = (Entry.UpdatedAt, colors, pixels);
        if (pictured == want) return;
        if (pictured?.Colors != colors) thumb.Background = BoardPanelKit.Frozen(colors.Ground);
        pictured = want;
        load(Entry, picture =>
        {
            if (pictured != want) return;
            var brush = new ImageBrush(picture) { Stretch = Stretch.UniformToFill };
            brush.Freeze();
            thumb.Background = brush;
        });
    }

    public void Restyle() => Restyles.Walk(face);

    /// Its measures in a side of full width or a narrow one.
    public void SetNarrow(bool narrow)
    {
        double height = narrow ? Short : Tall;
        face.Height = height;
        thumb.Width = narrow ? SmallThumbWidth : ThumbWidth;
        thumb.Height = narrow ? SmallThumbHeight : ThumbHeight;
        // on the name's line
        more.Margin = new Thickness(0, ((height - NameLine - LineGap - SubLine) / 2) + ((NameLine - MoreSide) / 2), 0, 0);
    }

    /// The menu under 더보기 opened or closed: the button stays while it is open.
    public void SetMenuOpen(bool open) => face.Held = open;

    /// The name becomes a box to type in: Enter or a press elsewhere keeps what was typed, Esc leaves the name.
    public void BeginRename()
    {
        if (nameBox is not null) return;
        bool byKeyboard = face.IsKeyboardFocused;
        var box = BoardPanelKit.TextInput(NameOf(Entry), multiline: false);
        box.FontSize = title.FontSize;
        box.FontWeight = title.FontWeight;
        AutomationProperties.SetName(box, Tr("보드 이름", "Board name"));
        bool done = false;
        void End(bool keep)
        {
            if (done) return;
            done = true;
            words.Children.Remove(nameBox);
            nameBox = null;
            endNaming = null;
            title.Visibility = Visibility.Visible;
            SyncMore();
            string next = box.Text.Trim();
            if (keep && next.Length > 0 && next != NameOf(Entry)) renamed(this, next);
        }
        box.PreviewKeyDown += (_, e) =>
        {
            if (e.Key is not (Key.Enter or Key.Escape)) return;
            End(e.Key == Key.Enter);
            if (byKeyboard) face.Focus(); // back where the keyboard was
            e.Handled = true;
        };
        box.LostKeyboardFocus += (_, _) => End(true);
        endNaming = () => End(true);
        nameBox = BoardPanelKit.Well(box);
        nameBox.Height = BoxHeight;
        nameBox.Padding = new Thickness(BoxPad - nameBox.BorderThickness.Left, 0, BoxPad - nameBox.BorderThickness.Right, 0);
        nameBox.Margin = new Thickness(-BoxPad, (NameLine - BoxHeight) / 2, 0, (NameLine - BoxHeight) / 2);
        title.Visibility = Visibility.Collapsed;
        SyncMore();
        words.Children.Insert(0, nameBox);
        box.Loaded += (_, _) =>
        {
            box.Focus();
            box.SelectAll();
        };
    }

    /// A press on `at`, or the name of another board typed next: what was typed here is kept and the box goes, unless the
    /// press was in the box itself.
    public void EndRename(Visual? at = null)
    {
        if (nameBox is null || (at is not null && nameBox.IsAncestorOf(at))) return;
        endNaming?.Invoke();
    }

    public static string NameOf(BoardIndexEntry entry) =>
        string.IsNullOrWhiteSpace(entry.Title) ? Tr("이름 없는 보드", "Untitled Board") : entry.Title.Trim();

    /// The board's ground, until its picture comes.
    public static SolidColorBrush Ground() => BoardPanelKit.Frozen(BoardCanvasColors.FromTheme().Ground);

    private static string Ago(long utcMs)
    {
        DateTime at = DateTimeOffset.FromUnixTimeMilliseconds(utcMs).LocalDateTime;
        return at.Date == DateTime.Today.AddDays(-1) && DateTime.Now - at >= TimeSpan.FromHours(1) ? Tr("어제", "Yesterday") : ToolUi.Ago(at);
    }

    /// 더보기 and its room beside the name.
    private void SyncMore()
    {
        bool shown = face.Lit && nameBox is null;
        more.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        title.Margin = new Thickness(0, 0, shown ? MoreSide + 4 : 0, 0);
    }
}
