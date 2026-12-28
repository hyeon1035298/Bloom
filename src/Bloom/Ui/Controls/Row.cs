using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Search;

namespace Bloom.Ui;

/// One selectable line in a list (results, actions, settings).
internal sealed class Row : SmoothBorder
{
    public ResultItem? Item { get; private set; } // this opening's (Reuse puts the new one in)
    public bool Selectable = true;
    private bool selected, hover, lifted;
    public Action? Clicked, RightClicked;
    public Action? Tick; // once a second while shown (a live accessory)
    public Action<ActionItem>? SideClicked; // the item's side button (관리자로 실행) was pressed
    private static Row? pressed; // the row the left button last went down on: only a release on it clicks it
    private SmoothBorder? side;
    private FrameworkElement? enter; // a result's ↵ key cap, on the selected row only: made when the row is first selected
    private int enterColumn = -1; // the column Result keeps for it; -1 on a row that has none
    private FrameworkElement? number; // while Alt is held: the digit that runs this row (Launcher.ShowNumbers)
    private FrameworkElement? icon; // a result's icon box, put in again by SetIcon (a site's icon that arrived later)
    public readonly Grid Cells;
    private TextBlock? title; // a result's title
    private double titleShare; // how much of the row it takes at most, the subtitle has the rest; 0: all it is given

    // the title's share of a result row: 400 or, with no subtitle, 600 of the 728 px a row has in a launcher of the
    // default size, so a wider launcher shows more of both
    private const double TitleShare = 400.0 / 728, LoneTitleShare = 600.0 / 728;

    /// A result's height: on the home (a glance over many), in a search or a tool's list, and with a second line of words.
    public const double HomeHeight = 36, ListHeight = 42;
    public const double TwoLineHeight = 58;

    /// A result's words: its title, and what is said after it, under it or at its end.
    private const double TitleSize = 14, RestSize = 12;

    /// A result of one line among those of two, on their larger tile (the places to look elsewhere, under the files).
    public const double UnderTwoLinesHeight = 48;

    /// Between a result's icon, its words and what is at its end.
    private const double CellGap = 12;

    /// A press anywhere in a window forgets the row pressed before (a row's own press, nearer the mouse, comes after it):
    /// a row is clicked by a press and a release both on it.
    static Row() => EventManager.RegisterClassHandler(typeof(Window), PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => pressed = null), true);

    public Row(ResultItem? item, double height = 42)
    {
        Item = item;
        Height = height;
        CornerRadius = Radii.Row;
        Margin = new Thickness(8, 0, 8, 0);
        Padding = new Thickness(0, 0, 16, 0);
        Background = Brushes.Transparent;
        Cells = new Grid();
        Cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(13) }); // the row's own inset
        Child = Cells;
        MouseEnter += (_, _) =>
        {
            hover = true;
            Paint();
        };
        MouseLeave += (_, _) =>
        {
            if (pressed == this) pressed = null;
            hover = false;
            Paint();
        };
        AddHandler(PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => pressed = this), true);
        MouseLeftButtonUp += (_, e) =>
        {
            bool mine = pressed == this; // not a button held on from what is gone (a list drawn anew under it)
            pressed = null;
            if (mine) Clicked?.Invoke();
            e.Handled = true;
        };
        MouseRightButtonUp += (_, e) =>
        {
            RightClicked?.Invoke();
            e.Handled = true;
        };
    }

    /// A result or a named action is a button. A row that only holds other controls lets them speak for themselves.
    protected override AutomationPeer? OnCreateAutomationPeer() =>
        AutomationProperties.GetName(this).Length > 0 || (Item is not null && Clicked is not null) ? new Peer(this) : base.OnCreateAutomationPeer();

    private sealed class Peer(Row row) : InvokeBorder.Peer(row, () => row.Clicked?.Invoke())
    {
        protected override string GetNameCore() => AutomationProperties.GetName(Owner) is { Length: > 0 } name ? name : ((Row)Owner).Item?.Title ?? base.GetNameCore();

        protected override string GetItemStatusCore() => ((Row)Owner).Selected ? Tr("선택됨", "Selected") : base.GetItemStatusCore();
    }

    /// A result's title gets its share of the width the row has now, before the row's cells are measured.
    protected override Size MeasureOverride(Size constraint)
    {
        if (title is not null && titleShare > 0 && !double.IsInfinity(constraint.Width))
            title.MaxWidth = Math.Max(0, constraint.Width - Padding.Left - Padding.Right) * titleShare;
        return base.MeasureOverride(constraint);
    }

    public void Add(UIElement el, GridLength width)
    {
        if (el is Switch) ButtonPress.On(this);
        Cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Grid.SetColumn(el, Cells.ColumnDefinitions.Count - 1);
        Cells.Children.Add(el);
    }

    /// The icon drawn anew from `spec` in the same place (a row built before its site's icon was kept).
    public void SetIcon(IconSpec spec)
    {
        if (Item is null) return;
        if (icon is null) return;
        Item.Icon = spec;
        var fresh = iconTile > 0 ? Icons.OnTile(spec, iconTile) : Icons.Build(spec);
        if (lit) SelectedTone.Set(fresh, true); // put on a row already chosen
        fresh.Margin = icon.Margin;
        Grid.SetColumn(fresh, Grid.GetColumn(icon));
        int at = Cells.Children.IndexOf(icon);
        if (at < 0) return;
        Cells.Children.RemoveAt(at);
        Cells.Children.Insert(at, fresh);
        icon = fresh;
    }

    /// Whether the row draws its cells (a calculator or card row draws a frame of its own instead, with no place for a
    /// key cap).
    public bool ShowsCells => ReferenceEquals(Child, Cells);

    /// Where a row with a layout of its own (a timer's card, a start button) has its key caps; null: it has no place.
    public Panel? CapPlace;

    /// What the digit takes the place of while it shows, in a row with no room beside it.
    public UIElement? CapOver;

    /// The room the digit's key cap brings before itself: one that stands in the middle of something takes it off.
    public const double CapLead = 8;

    /// Whether the row can show the digit that runs it.
    public bool TakesNumber => ShowsCells || CapPlace is not null || OwnNumber is not null;

    /// While Alt is held, the key cap of the digit that runs this row with Alt (1…9) at its end; null hides it.
    public void ShowNumber(int? digit)
    {
        if (OwnNumber is not null)
        {
            OwnNumber(digit);
            return;
        }
        if (number is not null)
        {
            (CapPlace ?? Cells).Children.Remove(number); // its column stays, empty and Auto (no width) until a cap goes back in
            number = null;
        }
        if (CapOver is not null) CapOver.Visibility = digit is null ? Visibility.Visible : Visibility.Hidden;
        if (digit is not { } d) return;
        var cap = Keys.Cap(d.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (lit) SelectedTone.Set(cap, true); // put on a row already chosen
        cap.Margin = new Thickness(CapLead, 0, 0, 0);
        number = cap;
        if (CapPlace is not null)
        {
            CapPlace.Children.Add(cap);
            return;
        }
        if (numberColumn < 0)
        {
            Add(cap, GridLength.Auto);
            numberColumn = Cells.ColumnDefinitions.Count - 1;
        }
        else
        {
            Grid.SetColumn(cap, numberColumn);
            Cells.Children.Add(cap);
        }
    }

    private int numberColumn = -1;

    public bool Selected
    {
        get => selected;
        set
        {
            bool changed = selected != value;
            selected = value;
            Paint();
            if (changed && Theme.P.ContrastTheme) InvalidateVisual();
            if (changed && selected && Item is null && IsVisible && Announcements.Listening)
                Announcements.Say(this, AutomationProperties.GetName(this), "row");
        }
    }

    /// A contrast theme has one paper colour for all rows. Draw the choice inside the row without
    /// changing its size or placing a highlight behind text in the window's ink.
    protected override void OnRender(DrawingContext dc)
    {
        base.OnRender(dc);
        if (Theme.P.ContrastTheme && selected && ActualWidth > 2 && ActualHeight > 2)
            dc.DrawGeometry(null, new Pen(Theme.P.Mark, 2), Shape(new Rect(1, 1, ActualWidth - 2, ActualHeight - 2), CornerRadius, 1));
    }

    /// Being dragged to another place (RowReorder): a solid fill, over the rows it passes.
    public bool Lifted
    {
        get => lifted;
        set
        {
            lifted = value;
            Paint();
        }
    }

    /// Shown again as it was (the launcher's kept home): no hover or selection left from before, a live accessory up to
    /// date. Already on screen, keep the current selection. `fresh` is this opening's item, shown alike: what
    /// the row runs is that one (the old one's actions may hang on what is gone, a clip copied again).
    public void Reuse(ResultItem? fresh, bool live = false)
    {
        Item = fresh;
        if (!live)
        {
            hover = false;
            Selected = false;
        }
        Tick?.Invoke();
    }

    // The mouse may never leave a window that hid under it.
    internal void ForgetHover()
    {
        if (!hover) return;
        hover = false;
        Paint();
    }

    private void Paint()
    {
        if (CalcFrame is not null)
        {
            // the card's own plane, as a row's
            CalcFrame.Background = selected ? Theme.P.PaneOn : Theme.P.Pane;
            Background = Brushes.Transparent;
            return;
        }
        if (side is not null) side.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        if (OwnLook is not null)
        {
            Background = Brushes.Transparent;
            OwnLook(selected);
            return;
        }
        // the chosen row by its fill alone (no mark in the accent: that is for what is on)
        var (on, over) = ReferenceEquals(Rest, Theme.P.Pane) ? (Theme.P.PaneOn, Theme.P.PaneOver) : (Theme.P.Selected, Theme.P.Hover);
        Background = lifted ? Theme.P.Popup : selected ? on : hover && Selectable ? over : Rest ?? Brushes.Transparent;
        bool canEnter = selected && Item is { Run: not null };
        if (canEnter && enter is null && enterColumn >= 0)
        {
            var cap = Keys.Cap(Keys.Enter);
            cap.SetResourceReference(VisibilityProperty, ActionPanel.ResultHints);
            cap.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(cap, enterColumn);
            Cells.Children.Add(cap);
            enter = cap;
        }
        if (enter is not null)
        {
            if (!canEnter) enter.Visibility = Visibility.Collapsed;
            else if (enter.Visibility == Visibility.Collapsed) enter.SetResourceReference(VisibilityProperty, ActionPanel.ResultHints);
        }
        bool want = selected && !lifted;
        if (want == lit) return;
        lit = want;
        SelectedTone.Set(Cells, lit);
    }

    /// Whether the row's words and tiles are lit for the plane under them (SelectedTone).
    private bool lit;

    /// A list's row next to the launcher's edges: its plane RowEdge in from them, its words on the line every other
    /// thing of the launcher starts from (LauncherSpace.Side).
    private static Row Line(ResultItem item, double height)
    {
        var r = new Row(item, height)
        {
            CornerRadius = Radii.Row,
            Margin = new Thickness(LauncherSpace.RowEdge, 0, LauncherSpace.RowEdge, 0),
            Padding = new Thickness(0, 0, LauncherSpace.RowPad, 0),
        };
        r.Cells.ColumnDefinitions[0].Width = new GridLength(LauncherSpace.RowPad);
        return r;
    }

    private double iconTile; // the size of the launcher's icon tile its icon is on (Icons.OnTile); 0: a bare icon box

    /// Its icon on a tile of `tile`, `gap` before its words; SetIcon can change it.
    public void AddIcon(IconSpec spec, double tile, double gap = CellGap)
    {
        iconTile = tile;
        icon = Icons.OnTile(spec, tile);
        icon.Margin = new Thickness(0, 0, gap, 0);
        Add(icon, GridLength.Auto);
    }

    /// What a result says at its end: its accessory (a live one kept up to date by Tick), or the keys that run it.
    public void AddAccessory(double size, Brush ink)
    {
        if (Item is not { } item) return;
        if (item.Keyword is { Length: > 0 } keyword)
        {
            var cap = Keys.Cap(keyword);
            cap.Margin = new Thickness(CellGap, 0, 0, 0);
            cap.MaxWidth = 100;
            cap.ToolTip = keyword;
            Add(cap, GridLength.Auto);
            accessory = cap;
            return;
        }
        if (item.AccessoryKeys is { } keys)
        {
            var caps = Keys.Caps(keys);
            caps.Margin = new Thickness(CellGap - Keys.Gap, 0, 0, 0);
            Add(caps, GridLength.Auto);
            accessory = caps;
            return;
        }
        if ((item.Accessory ?? item.Live?.Invoke()) is not { } words) return;
        var a = Theme.T(words, size, item.AccessoryWarn ? Theme.P.Warn : ink, Theme.Regular, false);
        a.Margin = new Thickness(CellGap, 0, 0, 0);
        Typography.SetNumeralAlignment(a, FontNumeralAlignment.Tabular);
        Add(a, GridLength.Auto);
        accessory = a;
        if (item.Live is not null) Tick = () => a.Text = Item?.Live?.Invoke() ?? a.Text;
    }

    private FrameworkElement? accessory; // what the result says at its end

    /// The end of the row left to what lies over it there, `room` wide (홈 편집's ✕), and taken back with 0: what it says at
    /// its end is hidden and keeps its place, and in a row with nothing there its words are cut that much earlier.
    public void LeaveEnd(double room)
    {
        if (accessory is not null) accessory.Visibility = room > 0 ? Visibility.Hidden : Visibility.Visible;
        else Cells.Margin = new Thickness(0, 0, room, 0);
    }

    /// The fill while neither chosen nor under the pointer (a value cell's card); none by default.
    public Brush? Rest;

    /// A row that draws its own chosen look (the palette's band rings its swatch and shows ↵ on it): no fill of the
    /// row's, only told when it is chosen or let go.
    public Action<bool>? OwnLook;

    /// … and one that has no end to put a key cap at, its digit while Alt is held (null: gone).
    public Action<int?>? OwnNumber;

    /// For a row as tall as the view leaves it: its height in a list's view so high, asked again as that changes
    /// (Launcher.FitRow).
    public Func<double, double>? HeightIn;

    /// The ↵ key cap's column at the row's end, empty and Auto (no width) until the row is first chosen: a list builds
    /// two dozen rows and one of them is selected.
    public void KeepEnter()
    {
        Cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        enterColumn = Cells.ColumnDefinitions.Count - 1;
    }

    /// The item's side action as a small button at the row's end, shown only on the selected row (not on hover).
    public void AddSide(ResultItem item)
    {
        if (item.Side is not { } act) return;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var g = Theme.Glyph(act.Glyph, 11, Theme.P.TextDim);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 1, 0, 0);
        sp.Children.Add(g);
        var words = Theme.T(act.SideLabel ?? Tr("관리자로 실행", "Run as administrator"), 12, Theme.P.TextDim, Theme.Medium, false);
        words.Margin = new Thickness(5, 0, 0, 0);
        sp.Children.Add(words);
        var b = new SmoothBorder
        {
            Child = sp,
            Background = Theme.P.Key,
            CornerRadius = Radii.Control(24),
            Padding = new Thickness(8, 3, 9, 4),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = act.SideLabel is null ? act.Keys : act.Title + ", " + act.Keys,
            Visibility = Visibility.Collapsed,
        };
        b.MouseLeftButtonUp += (_, e) =>
        {
            SideClicked?.Invoke(Item?.Side ?? act);
            e.Handled = true;
        };
        side = b;
        Add(b, GridLength.Auto);
    }

    /// The standard result line: icon on its tile, title, faint subtitle, accessory at the end. `height`: HomeHeight on
    /// the home, ListHeight elsewhere (the default). `icon` false: words alone, where every row of a block would have
    /// the same icon.
    public static Row Result(ResultItem item, double? height = null, double? tile = null, bool icon = true)
    {
        double tall = height ?? ListHeight, piece = tile ?? Icons.RowTile;
        var r = Line(item, tall);
        if (item.Tip is not null) r.ToolTip = item.Tip;
        if (icon) r.AddIcon(item.Icon, piece);
        var title = Theme.T(Core.Hangul.KeepAll(item.Title), TitleSize, Theme.P.Text);
        r.title = title;
        r.titleShare = item.Subtitle is null ? LoneTitleShare : TitleShare;
        if (item.Subtitle is null)
        {
            // alone it gives way to what is at the end: in a narrow column its share and that are more than the row
            title.HorizontalAlignment = HorizontalAlignment.Left;
            r.Add(title, new GridLength(1, GridUnitType.Star));
        }
        else
        {
            r.Add(title, GridLength.Auto);
            var sub = FolderText.Of(item, RestSize);
            sub.Margin = new Thickness(CellGap, 1, 0, 0);
            r.Add(sub, new GridLength(1, GridUnitType.Star));
        }
        r.AddAccessory(RestSize, Theme.P.TextFaint);
        r.AddSide(item);
        r.KeepEnter();
        return r;
    }

    /// A line of a home block whose rows would all have the same icon: words alone, from the line the header's start on to
    /// the one its end stands on. The title, what is said after it (which gives way to it), and at the end when it was,
    /// after a small pin where it is `pinned`.
    public static Row Words(ResultItem item, bool pinned = false, double wide = double.PositiveInfinity, double tab = 0, bool mark = false)
    {
        const double end = 12.5, pin = 10, pinGap = 6;
        double pad = DayRows.Out, height = HomeHeight, edge = LauncherSpace.Side - pad;
        var r = new Row(item, height)
        {
            CornerRadius = Radii.Row,
            Margin = new Thickness(edge, 0, edge, 0),
            Padding = new Thickness(0, 0, pad, 0),
            ToolTip = item.Tip,
        };
        r.Cells.ColumnDefinitions[0].Width = new GridLength(pad);
        if (mark)
        {
            r.icon = BareIcon.Boxed(item.Icon, DayList.Mark, DayList.Mark, Theme.P.TextDim);
            r.icon.HorizontalAlignment = HorizontalAlignment.Left;
            r.Add(r.icon, new GridLength(DayList.AfterMark));
        }
        r.title = Theme.T(Core.Hangul.KeepAll(item.Title), DayList.Name, Theme.P.Text);
        FrameworkElement words = r.title;
        if (item.Subtitle is { Length: > 0 } said && (tab > 0 || !double.IsFinite(wide)))
        {
            var after = Theme.T(Core.Hangul.KeepAll(said), end, Theme.P.TextFaint);
            if (tab > 0) words = new DayWords(r.title, after, tab - (mark ? DayList.AfterMark : 0));
            else
            {
                after.Margin = new Thickness(CellGap, 1, 0, 0);
                words = new NameTail(r.title, after);
            }
        }
        words.HorizontalAlignment = HorizontalAlignment.Left;
        r.Add(words, new GridLength(1, GridUnitType.Star));
        if (pinned)
        {
            var sign = Theme.Glyph(G.Pin, pin, Theme.P.TextFaint);
            sign.VerticalAlignment = VerticalAlignment.Center;
            sign.Margin = new Thickness(CellGap, 1, pinGap - CellGap, 0); // the time brings its own gap
            r.Add(sign, GridLength.Auto);
        }
        if (wide >= DayList.WithTime) r.AddAccessory(end, Theme.P.TextFaint);
        if (wide > 300) r.AddSide(item);
        if (wide >= DayList.WithTime) r.KeepEnter();
        return r;
    }

    /// The seat of a mark on the home, and what stands beside it: the second words of a row, and what is at its end.
    public const double SeatSize = 36, HomeRest = 12.5;

    /// A row of the home as its panel lays it, `height` high: its plane goes RowPad past its words on both sides.
    private static Row OnHome(ResultItem item, double height)
    {
        var r = new Row(item, height) { CornerRadius = Radii.Row, Margin = default, Padding = new Thickness(0, 0, LauncherSpace.RowPad, 0), ToolTip = item.Tip };
        r.Cells.ColumnDefinitions[0].Width = new GridLength(LauncherSpace.RowPad);
        return r;
    }

    /// One of the jobs of the home (JobRows): its tool's mark on a seat, `gap` before its title, that over the tool's name,
    /// and at the end when it began. `under` and `end`: what stands in the place of the name of the tool and of the time.
    public static Row Job(ResultItem item, double height, double gap, double size, FrameworkElement? under = null, FrameworkElement? end = null)
    {
        var r = OnHome(item, height);
        r.AddIcon(item.Icon, SeatSize, gap);
        if (item.Icon.Ai is not null && r.icon is SmoothBorder seat) seat.CornerRadius = Radii.Seat(SeatSize); // a mark's, not an app's
        r.AddTwoLines(size, HomeRest, under);
        if (end is null) r.AddAccessory(HomeRest, Theme.P.TextFaint);
        else
        {
            end.Margin = new Thickness(CellGap, 0, 0, 0);
            r.Add(end, GridLength.Auto);
        }
        r.KeepEnter();
        return r;
    }

    /// One line of the home: its AI's mark, its title, the words after it from `from` on (NameAndMore; 0: none), and what is at
    /// its end. `ink`: the title's.
    public static Row Lined(ResultItem item, double from, bool mark = true, Brush? ink = null)
    {
        var r = OnHome(item, HomeHeight);
        if (mark)
        {
            var sign = AiMark.Of(item.Icon.Ai, LinedMark);
            sign.Margin = new Thickness(0, 0, LinedLead - LinedMark, 0);
            r.Add(sign, GridLength.Auto);
        }
        r.title = Theme.T(Core.Hangul.KeepAll(item.Title), LinedSize, ink ?? Theme.P.Text);
        var more = item.Subtitle is { Length: > 0 } said ? Theme.T(Core.Hangul.KeepAll(said), HomeRest, Theme.P.TextFaint) : null;
        r.Add(new NameAndMore(r.title, more, from), new GridLength(1, GridUnitType.Star));
        r.AddAccessory(HomeRest, Theme.P.TextFaint);
        r.KeepEnter();
        return r;
    }

    /// Such a line's mark, from it to the title's start, and the title's size.
    private const double LinedMark = 16;
    public const double LinedLead = 28, LinedSize = 14.5;

    /// Where the second words of `items` start, lined up in rows `wide` across.
    public static double LinedFrom(IReadOnlyCollection<ResultItem> items, double wide) =>
        NameAndMore.From([.. items.Select(i => (Core.Hangul.KeepAll(i.Title), i.Subtitle))], LinedSize, LinedLead, CellGap + items.Max(i => TextWidth.Of(i.Accessory ?? "", HomeRest, Theme.Regular)), wide);

    /// A result with its subtitle on a line of its own under the title, on a larger tile: a list one looks through for a
    /// file or a clip, where the second line tells two alike apart. The accessory at the end in the middle.
    public static Row TwoLines(ResultItem item)
    {
        var r = Line(item, TwoLineHeight);
        r.AddIcon(item.Icon, Icons.TwoLineTile);
        r.AddTwoLines(TitleSize, RestSize);
        r.AddAccessory(13, Theme.P.TextDim);
        r.AddSide(item);
        return r;
    }

    /// The item's title over its subtitle, or over `under` in that one's place.
    private void AddTwoLines(double size, double rest, FrameworkElement? under = null)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        title = Theme.T(Core.Hangul.KeepAll(Item!.Title), size, Theme.P.Text);
        words.Children.Add(title);
        if ((under ?? (Item.Subtitle is { Length: > 0 } ? FolderText.Of(Item, rest) : null)) is { } sub)
        {
            sub.Margin = new Thickness(0, 2, 0, 0);
            words.Children.Add(sub);
        }
        Add(words, new GridLength(1, GridUnitType.Star));
    }

    /// One of the colour view's value cells, side by side under its stage: a card with the format's name small over its
    /// value (HEX, RGB, HSL), or a glyph and words (최근 색에 추가, 화면에서 색 찍기); ↵ while chosen. `small`: the short
    /// launcher's (760 × 476) lower card.
    public static Row Cell(ResultItem item, bool small)
    {
        var r = new Row(item, small ? 44 : 54)
        {
            CornerRadius = Radii.Raised,
            Margin = new Thickness(small ? 3 : 4, 0, small ? 3 : 4, 0),
            Padding = new Thickness(0, 0, small ? 9 : 12, 0),
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Rest = Theme.P.Pane,
        };
        r.Background = r.Rest;
        r.Cells.ColumnDefinitions[0].Width = new GridLength(small ? 10 : 13);
        if (item.Icon is { Fill: null, Glyph: not '\0' })
        {
            var icon = Icons.Build(item.Icon, small ? 24 : 28);
            icon.Margin = new Thickness(0, 0, small ? 9 : 12, 0);
            r.Add(icon, GridLength.Auto);
            r.icon = icon;
            r.Add(Theme.T(item.Title, small ? 13 : 14, Theme.P.Text, Theme.Medium), new GridLength(1, GridUnitType.Star));
        }
        else
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(Theme.T(item.Subtitle ?? "", small ? 10.5 : 11.5, Theme.P.TextFaint));
            var value = Theme.T(item.Title, small ? 13.5 : 15.5, Theme.P.Text, Theme.Medium);
            value.Margin = new Thickness(0, small ? 0 : 1, 0, 0);
            words.Children.Add(value);
            r.Add(words, new GridLength(1, GridUnitType.Star));
        }
        r.KeepEnter();
        return r;
    }

    /// The narrow line next to the preview pane: icon and title (the pane shows the rest).
    public static Row Compact(ResultItem item, bool accessory)
    {
        // A keyword's row keeps its accessory and what tells its name apart (the kind or site).
        if (item.Data is UserCommand or Quicklink) return Result(item);
        const double tile = Icons.RowTile;
        var r = Line(item, ListHeight);
        r.AddIcon(item.Icon, tile);
        r.title = Theme.T(Core.Hangul.KeepAll(item.Title), TitleSize, Theme.P.Text);
        r.Add(r.title, new GridLength(1, GridUnitType.Star));
        if (accessory) r.AddAccessory(RestSize, Theme.P.TextFaint);
        r.AddSide(item);
        return r;
    }

    /// A tool keeps the same drop item for dragged files and a paste from the keyboard.
    public static Row DropTile(ResultItem item)
    {
        var drop = (LabHomeBlocks.Drop)item.Data!;
        return new Row(item, drop.Height)
        {
            CornerRadius = Radii.Row,
            Margin = default,
            Padding = default,
            Child = new LabRow(item, drop.Seat),
            Cursor = Cursors.Hand,
            ToolTip = item.Tip,
        };
    }

    public void Light(bool on)
    {
        if (Child is LabRow drop) drop.Light(on);
    }

    /// The calculator answer: the expression on the left, the result large on the right.
    public static Row Calc(ResultItem item)
    {
        var r = new Row(item, 96) { CornerRadius = Radii.Pane, Margin = new Thickness(LauncherSpace.RowEdge, 0, LauncherSpace.RowEdge, 6), Padding = new Thickness(0) };
        r.Cells.ColumnDefinitions.Clear();
        var card = new Grid();
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
        card.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) });
        var left = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 0, 0) };
        var expr = Theme.T(item.CalcExpr ?? "", 17, Theme.P.TextDim);
        left.Children.Add(expr);
        var cap1 = Theme.T(item.CalcCaption ?? Tr("수식", "Expression"), 11.5, Theme.P.TextFaint);
        cap1.Margin = new Thickness(0, 6, 0, 0);
        left.Children.Add(cap1);
        card.Children.Add(left);
        var arrow = Theme.Glyph('', 14, Theme.P.TextFaint);
        Grid.SetColumn(arrow, 1);
        card.Children.Add(arrow);
        var right = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 22, 0) };
        var val = Theme.T(item.CalcValue ?? "", item.CalcValue is { Length: > 18 } ? 21 : 28, Theme.P.Text, Theme.Medium);
        Typography.SetNumeralAlignment(val, FontNumeralAlignment.Tabular);
        right.Children.Add(val);
        var cap2 = Theme.T(item.CalcDetail ?? Tr("결과, Enter로 복사", "Result, Enter to copy"), 11.5, Theme.P.TextFaint);
        cap2.Margin = new Thickness(0, 4, 0, 0);
        right.Children.Add(cap2);
        Grid.SetColumn(right, 2);
        card.Children.Add(right);
        var frame = new SmoothBorder { Background = Theme.P.Pane, BorderBrush = Theme.P.CardLine, BorderThickness = new Thickness(1), CornerRadius = Radii.Pane, Child = card };
        r.Child = frame;
        r.CalcFrame = frame;
        return r;
    }

    public Border? CalcFrame;
}

internal static class Section2
{
    /// The mark on the line with a home block's title: 홈 편집's tools stand on it
    /// (Launcher.HomeEditLayer.cs).
    public static readonly object HeadTag = new();

    /// A list header over what it names: the title, a small note on the right and, when given, a ↻ after the
    /// note. `fold` (a home block): a chevron left of the title, and a click on either folds the block or (`folded`)
    /// opens it again. `open` (a home block that is a window's part, while it does not fold): a click on the title opens
    /// that window. `extra`: what stands at the right before the note (Choice); one taller than the header hangs over its
    /// room above and below, so the header keeps its height. Beside a title that leaves too little room the note goes
    /// first, then the ↻ (HeadEnd). `words`: the title as a block of the home writes it, whose note is as large as what is at
    /// the end of its rows.
    public static Grid Header(string title, string? note, Action? reload = null, Action? fold = null, bool folded = false, Action? open = null, FrameworkElement? extra = null, TextBlock? words = null)
    {
        var g = new Grid { Tag = HeadTag, Height = LauncherSpace.HeadHeight, Margin = new Thickness(LauncherSpace.Side, LauncherSpace.HeadAbove, LauncherSpace.Side, LauncherSpace.HeadBelow) };
        var name = words ?? Theme.Title(title, 13, Theme.P.TextFaint);
        if (extra is Border { Child: HeadEnd }) name.Margin = new Thickness(0, 0, HeadEnd.Reserve, 0);
        if (fold is null && open is not null) g.Children.Add(Opener(name, open));
        else if (fold is null) g.Children.Add(name);
        else
        {
            // the chevron in the margin: the title stays where it is on any home
            var chevron = Theme.Glyph(folded ? G.Right : G.Down, 8.5, Theme.P.TextFaint);
            chevron.VerticalAlignment = VerticalAlignment.Center;
            chevron.Margin = new Thickness(0, 1, 5, 0);
            var toggle = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-14, 0, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = folded ? Tr("펼치기", "Expand") : Tr("접기", "Collapse") };
            toggle.Children.Add(chevron);
            toggle.Children.Add(name);
            var rest = name.Foreground;
            toggle.MouseEnter += (_, _) => chevron.Foreground = name.Foreground = Theme.P.Text;
            toggle.MouseLeave += (_, _) => (chevron.Foreground, name.Foreground) = (Theme.P.TextFaint, rest);
            toggle.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
            toggle.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                fold();
            };
            g.Children.Add(toggle);
        }
        // taller than the header where something in it is (a choice, a press area), about the header's middle
        Panel right = extra is null ? new StackPanel { Orientation = Orientation.Horizontal } : new HeadEnd(g.Children[0]);
        right.HorizontalAlignment = HorizontalAlignment.Right;
        right.VerticalAlignment = VerticalAlignment.Center;
        right.Margin = new Thickness(0, -LauncherSpace.HeadBelow, 0, -LauncherSpace.HeadBelow);
        if (extra is not null)
        {
            extra.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(extra);
        }
        if (note is not null)
        {
            var n = Theme.T(note, words is null ? 12 : Row.HomeRest, Theme.P.TextFaint);
            Typography.SetNumeralAlignment(n, FontNumeralAlignment.Tabular);
            if (extra is not null) n.Margin = new Thickness(NoteGap, 0, 0, 0);
            HeadEnd.SetGives(n, 1);
            right.Children.Add(n);
        }
        if (reload is not null)
        {
            var icon = Theme.Glyph(G.Refresh, 12, Theme.P.TextFaint);
            var b = new Border { Background = Brushes.Transparent, Padding = new Thickness(8, 4, 0, 4), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr("새로고침", "Refresh"), Child = icon };
            b.MouseEnter += (_, _) => icon.Foreground = Theme.P.Text;
            b.MouseLeave += (_, _) => icon.Foreground = Theme.P.TextFaint;
            b.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
            b.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                reload();
            };
            HeadEnd.SetGives(b, 2);
            right.Children.Add(b);
        }
        g.Children.Add(right);
        return g;
    }

    /// The head of home block `s` (Ui\Home\HomeBlockView.cs): its name in the ink and a size over what it names, in the middle
    /// of its line and as wide as the block's words. `fold`: what a click on a folded one does.
    public static Grid HomeHead(Search.Section s, Core.HomeHead size, Action? fold)
    {
        const double small = 14, large = 21, line = 1.5;
        string title = s.Title ?? "";
        double letters = size == Core.HomeHead.Large ? large : small;
        var words = Theme.T(title, letters, Theme.P.Text, Theme.Semi);
        var g = s.Collapsed ? Header(title, s.Note, s.Reload, fold, true, words: words) : Header(title, s.Note, s.Reload, open: s.Open, extra: s.Choice?.Invoke(), words: words);
        (g.Height, g.Margin, g.VerticalAlignment) = (Math.Round(letters * line), default, VerticalAlignment.Center);
        return g;
    }

    /// From what a header lets choose to the note after it.
    private const double NoteGap = 18;

    /// A word at a home block's end of the header that opens the whole of what the block shows a part of (`extra`).
    public static FrameworkElement Link(string words, string tip, Action open)
    {
        var text = Theme.T(words, Row.HomeRest, Theme.P.TextFaint, ellipsis: false);
        return Press(new InvokeBorder(open), text, tip, open, Theme.P.TextFaint, text);
    }

    /// What a header lets choose (`extra`): the one chosen, `words`, with a chevron after it. A press has `open` show the
    /// others under it. `name`: what it says to a screen reader.
    public static HeadChoice Choice(string words, string name, string tip, Action<FrameworkElement> open)
    {
        HeadChoice hit = null!;
        void Open() => open(hit);
        var down = Theme.Glyph(G.Down, 9, Theme.P.TextFaint);
        down.VerticalAlignment = VerticalAlignment.Center;
        down.Margin = new Thickness(6, 1, 0, 0);
        var both = new StackPanel { Orientation = Orientation.Horizontal };
        both.Children.Add(Theme.T(words, 12.5, Theme.P.Text, ellipsis: false));
        both.Children.Add(down);
        hit = Press(new HeadChoice(Open), both, tip, Open, Theme.P.TextFaint, down);
        AutomationProperties.SetName(hit, name);
        return hit;
    }

    /// A sign and a word at the header's end. On a narrow plate the sign keeps the whole action and its spoken name.
    public static FrameworkElement Adder(string words, string tip, Action add, char glyph = G.Add)
    {
        var sign = Theme.Glyph(glyph, HeadEnd.Sign, Theme.P.TextDim);
        sign.Width = HeadEnd.Sign;
        sign.VerticalAlignment = VerticalAlignment.Center;
        var text = Theme.T(words, 12.5, Theme.P.TextDim, ellipsis: false);
        text.Margin = new Thickness(6, 0, 0, 0);
        HeadEnd.SetGives(text, 1);
        var both = new HeadEnd { Children = { sign, text } };
        var hit = Press(new InvokeBorder(add), both, tip, add, Theme.P.TextDim, sign, text);
        AutomationProperties.SetName(hit, words);
        return hit;
    }

    /// Has `hit` do `open` as words pressed at a header's end, `inks` lit from their `rest` colour under the pointer.
    private static T Press<T>(T hit, FrameworkElement shown, string tip, Action open, Brush rest, params TextBlock[] inks) where T : InvokeBorder
    {
        // presses a little past its words on every side; their own end stays on the header's
        (hit.Child, hit.Background, hit.Padding, hit.Cursor, hit.ToolTip) = (shown, Brushes.Transparent, new Thickness(HeadEnd.Lead, 4, 0, 4), Cursors.Hand, tip);
        void Ink(Brush to)
        {
            foreach (var t in inks) t.Foreground = to;
        }
        hit.MouseEnter += (_, _) => Ink(Theme.P.Text);
        hit.MouseLeave += (_, _) => Ink(rest);
        hit.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
        hit.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            open();
        };
        return hit;
    }

    /// A header's title that opens something when clicked: lit under the pointer as the fold's toggle is.
    private static FrameworkElement Opener(TextBlock name, Action open)
    {
        var hit = new Border { Background = Brushes.Transparent, HorizontalAlignment = HorizontalAlignment.Left, Cursor = Cursors.Hand, ToolTip = Tr("열기", "Open"), Child = name };
        var rest = name.Foreground;
        hit.MouseEnter += (_, _) => name.Foreground = Theme.P.Text;
        hit.MouseLeave += (_, _) => name.Foreground = rest;
        hit.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
        hit.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            open();
        };
        return hit;
    }
}
