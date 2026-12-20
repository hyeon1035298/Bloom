using System;
using System.Windows;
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
    private FrameworkElement? side;
    private FrameworkElement? enter; // a result's ↵ key cap, on the selected row only: made when the row is first selected
    private int enterColumn = -1; // the column Result keeps for it; -1 on a row that has none
    private FrameworkElement? number; // while Alt is held: the digit that runs this row (Launcher.ShowNumbers)
    private FrameworkElement? icon; // a result's icon box, put in again by SetIcon (a site's icon that arrived later)
    public readonly Grid Cells;
    private TextBlock? title; // a result's title (Result): up to its share of the row, the subtitle takes the rest
    private double titleShare;

    // the title's share of a result row: 400 or, with no subtitle, 600 of the 728 px a row has in a launcher of the
    // default size, so a wider launcher shows more of both
    private const double TitleShare = 400.0 / 728, LoneTitleShare = 600.0 / 728;

    /// A card's height with one line under its name (Card), and each further line's.
    private const double CardHeight = 54, CardAboutLine = 16;

    /// A press anywhere in a window forgets the row pressed before (a row's own press, nearer the mouse, comes after it):
    /// a row is clicked by a press and a release both on it.
    static Row() => EventManager.RegisterClassHandler(typeof(Window), PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler((_, _) => pressed = null), true);

    public Row(ResultItem? item, double height = 42)
    {
        Item = item;
        Height = height;
        CornerRadius = Radii.Row(8);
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

    /// A result's title gets its share of the width the row has now, before the row's cells are measured.
    protected override Size MeasureOverride(Size constraint)
    {
        if (title is not null && !double.IsInfinity(constraint.Width))
            title.MaxWidth = Math.Max(0, constraint.Width - Padding.Left - Padding.Right) * titleShare;
        return base.MeasureOverride(constraint);
    }

    public void Add(UIElement el, GridLength width)
    {
        Cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Grid.SetColumn(el, Cells.ColumnDefinitions.Count - 1);
        Cells.Children.Add(el);
    }

    /// The icon drawn anew from `spec` in the same place (a row built before its site's icon was kept).
    public void SetIcon(IconSpec spec)
    {
        if (icon is null || Item is null) return;
        Item.Icon = spec;
        var fresh = Icons.Build(spec);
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

    /// While Alt is held, the key cap of the digit that runs this row with Alt (1…9) at its end; null hides it.
    public void ShowNumber(int? digit)
    {
        if (number is not null)
        {
            Cells.Children.Remove(number); // its column stays, empty and Auto (no width) until a cap goes back in
            number = null;
        }
        if (digit is not { } d) return;
        var cap = Keys.Cap(d.ToString(System.Globalization.CultureInfo.InvariantCulture));
        if (inked) SelectedInk.Set(cap, true); // put on a row already lit
        cap.Margin = new Thickness(8, 0, 0, 0);
        number = cap;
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
            selected = value;
            Paint();
        }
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

    /// Shown again as it was (the launcher's kept home): no hover or selection left from before (a hidden window's rows
    /// may never hear the mouse leave), a live accessory up to date. `fresh` is this opening's item, shown alike: what
    /// the row runs is that one (the old one's actions may hang on what is gone, a clip copied again).
    public void Reuse(ResultItem? fresh)
    {
        Item = fresh;
        hover = false;
        selected = false;
        Paint();
        Tick?.Invoke();
    }

    private void Paint()
    {
        if (CalcFrame is not null)
        {
            CalcFrame.BorderBrush = selected ? Theme.P.Accent : Theme.P.CardLine;
            Background = Brushes.Transparent;
            return;
        }
        if (OwnLook is not null)
        {
            Background = Brushes.Transparent;
            OwnLook(selected);
            return;
        }
        // the chosen row by its fill alone (no mark in the accent: that is for what is on); 이슬 fills a list's chosen
        // row with the accent instead (Filled)
        bool filled = Filled;
        Background = lifted ? Theme.P.Popup : filled ? Theme.P.Dew.Sel : selected ? Current : hover && Selectable ? Theme.P.Hover : Rest ?? Brushes.Transparent;
        if (side is not null) side.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        if (selected && enter is null && enterColumn >= 0)
        {
            var cap = Keys.Cap("↵");
            cap.Margin = new Thickness(8, 0, 0, 0);
            Grid.SetColumn(cap, enterColumn);
            Cells.Children.Add(cap);
            enter = cap;
        }
        if (enter is not null) enter.Visibility = selected ? Visibility.Visible : Visibility.Collapsed;
        if (filled == inked) return;
        // the light and shade lines of the fill, and its OffWhite words; only a row that was filled gives them back,
        // so the default style never reaches here
        TopLine = filled ? Theme.P.Dew.SelTop : null;
        BottomLine = filled ? Theme.P.Dew.SelBottom : null;
        SelectedInk.Set(Cells, filled);
        inked = filled;
    }

    private bool inked; // its words are OffWhite on the accent (SelectedInk)

    /// The fill while neither chosen nor under the pointer (a value cell's card); none by default.
    public Brush? Rest;

    /// A row that draws its own chosen look (the palette's band rings its swatch and shows ↵ on it): no fill of the
    /// row's, only told when it is chosen or let go.
    public Action<bool>? OwnLook;

    /// The ↵ key cap's column at the row's end, empty and Auto (no width) until the row is first chosen: a list builds
    /// two dozen rows and one of them is selected.
    public void KeepEnter()
    {
        Cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        enterColumn = Cells.ColumnDefinitions.Count - 1;
    }

    /// The chosen row's plain fill: 이슬's lighter step on a settings line (DewInk.Current), the theme's own elsewhere.
    private Brush Current => UiStyle.Dew && !Selectable ? Theme.P.Dew.Current : Theme.P.Selected;

    /// 이슬: the chosen row of a list (Selectable: launcher results, the actions panel, menus and pickers) filled with
    /// the accent. A settings line (not Selectable) keeps the plain fill under its controls.
    private bool Filled => selected && !lifted && Selectable && UiStyle.Dew && ShowsCells;

    /// The item's side action as a small button at the row's end, shown only on the selected row (not on hover).
    private void AddSide(ResultItem item)
    {
        if (item.Side is not { } act) return;
        var sp = new StackPanel { Orientation = Orientation.Horizontal };
        var g = Theme.Glyph(act.Glyph, 11, Theme.P.TextDim);
        g.VerticalAlignment = VerticalAlignment.Center;
        g.Margin = new Thickness(0, 1, 5, 0);
        sp.Children.Add(g);
        sp.Children.Add(Theme.T(act.SideLabel ?? Tr("관리자로 실행", "Run as administrator"), 12, Theme.P.TextDim, Theme.Medium, false));
        var b = new SmoothBorder
        {
            Child = sp,
            Background = Theme.P.Key,
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(8, 3, 9, 4),
            Margin = new Thickness(10, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            ToolTip = act.SideLabel is null ? act.Keys : act.Title + " · " + act.Keys,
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

    /// 홈 편집: the item's ✕ (ResultItem.Remove) at the row's end, always shown; a press takes the row off its block
    /// and never runs the row.
    private void AddRemove()
    {
        if (Item?.Remove is null) return;
        var x = HomeViews.EditButton(G.Close, Tr("이 블록에서 빼기", "Remove from this block"), true, () => Item?.Remove?.Invoke());
        x.Margin = new Thickness(8, 0, 0, 0);
        x.VerticalAlignment = VerticalAlignment.Center;
        Add(x, GridLength.Auto);
    }

    /// The standard result line: icon, title, dim subtitle, right accessory.
    public static Row Result(ResultItem item)
    {
        var r = new Row(item) { CornerRadius = Radii.ResultRow(8) };
        var icon = Icons.Build(item.Icon);
        icon.Margin = new Thickness(0, 0, 12, 0);
        r.Add(icon, GridLength.Auto);
        r.icon = icon;
        var title = Theme.T(Core.Hangul.KeepAll(item.Title), 14, Theme.P.Text, Theme.Medium);
        r.title = title;
        r.titleShare = item.Subtitle is null ? LoneTitleShare : TitleShare;
        r.Add(title, GridLength.Auto);
        var sub = Theme.T(item.Subtitle ?? "", 12.5, Theme.P.TextFaint);
        sub.Margin = new Thickness(10, 1, 8, 0);
        r.Add(sub, new GridLength(1, GridUnitType.Star));
        if ((item.Accessory ?? item.Live?.Invoke()) is { } acc)
        {
            var a = Theme.T(acc, 12, Theme.P.TextFaint, Theme.Regular, false);
            r.Add(a, GridLength.Auto);
            if (item.Live is not null) r.Tick = () => a.Text = r.Item?.Live?.Invoke() ?? a.Text;
        }
        r.AddSide(item);
        r.AddRemove();
        r.KeepEnter();
        return r;
    }

    /// One of the colour view's value cells, side by side under its stage: a card with the format's name small over its
    /// value (HEX, RGB, HSL), or a glyph and words (최근 색에 추가, 화면에서 색 찍기); ↵ while chosen. `small`: the short
    /// launcher's (760 × 476) lower card.
    public static Row Cell(ResultItem item, bool small)
    {
        var r = new Row(item, small ? 44 : 54)
        {
            CornerRadius = Radii.Card(small ? 9 : 10),
            Margin = new Thickness(small ? 3 : 4, 0, small ? 3 : 4, 0),
            Padding = new Thickness(0, 0, small ? 9 : 12, 0),
            BorderBrush = Theme.P.CardLine,
            BorderThickness = new Thickness(1),
            Rest = Theme.P.Card,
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
        var r = new Row(item) { CornerRadius = Radii.ResultRow(8) };
        var icon = Icons.Build(item.Icon);
        icon.Margin = new Thickness(0, 0, 12, 0);
        r.Add(icon, GridLength.Auto);
        r.icon = icon;
        r.Add(Theme.T(Core.Hangul.KeepAll(item.Title), 14, Theme.P.Text, Theme.Medium), new GridLength(1, GridUnitType.Star));
        if (accessory && (item.Accessory ?? item.Live?.Invoke()) is { } acc)
        {
            var a = Theme.T(acc, 11.5, Theme.P.TextFaint, Theme.Regular, false);
            a.Margin = new Thickness(8, 0, 0, 0);
            r.Add(a, GridLength.Auto);
            if (item.Live is not null) r.Tick = () => a.Text = r.Item?.Live?.Invoke() ?? a.Text;
        }
        r.AddSide(item);
        r.AddRemove();
        return r;
    }

    /// 홈 편집's "+ 블록 추가" at a column's end (Launcher.HomeAdd.cs): a dashed outline, the + and its words in the
    /// accent, the subtitle beside them, a chevron saying whether its cards show (`open`).
    public static Row AddTile(ResultItem item, bool open)
    {
        var r = new Row(item, 44) { CornerRadius = Radii.Row(10), Margin = new Thickness(16, 8, 16, 4), Padding = new Thickness(0), Cursor = Cursors.Hand };
        var frame = new Grid();
        r.Child = frame;
        frame.Children.Add(HomeViews.Dashes(Theme.P.Track));
        r.Cells.Margin = new Thickness(0, 0, 14, 0);
        frame.Children.Add(r.Cells);
        var plus = Theme.Glyph(G.Add, 11, Theme.P.AccentText);
        plus.Margin = new Thickness(0, 1, 10, 0);
        r.Add(plus, GridLength.Auto);
        r.Add(Theme.T(item.Title, 13.5, Theme.P.AccentText, Theme.Medium), GridLength.Auto);
        var sub = Theme.T(item.Subtitle ?? "", 12, Theme.P.TextFaint);
        sub.Margin = new Thickness(10, 1, 8, 0);
        r.Add(sub, new GridLength(1, GridUnitType.Star));
        r.Add(Theme.Glyph(open ? G.Up : G.Down, 9, Theme.P.TextFaint), GridLength.Auto);
        return r;
    }

    /// A 디자인 실험실 block's place to drop on (Ui\Launcher\Launcher.HomeLab.cs): a dashed outline, the experiment's glyph,
    /// what it takes and how to hand it over beneath; filled while files are held over it (Light).
    public static Row DropTile(ResultItem item)
    {
        var r = new Row(item, 58) { CornerRadius = Radii.Row(10), Margin = new Thickness(16, 4, 16, 6), Padding = new Thickness(0) };
        var frame = new Grid();
        r.Child = frame;
        frame.Children.Add(HomeViews.Dashes(Theme.P.Track));
        r.Cells.Margin = new Thickness(0, 0, 14, 0);
        frame.Children.Add(r.Cells);
        var icon = Icons.Build(item.Icon);
        icon.Margin = new Thickness(0, 0, 12, 0);
        r.Add(icon, GridLength.Auto);
        r.icon = icon;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Theme.T(item.Title, 13.5, Theme.P.Text, Theme.Medium));
        var how = Theme.T(item.Subtitle ?? "", 12, Theme.P.TextFaint);
        how.Margin = new Thickness(0, 2, 0, 0);
        words.Children.Add(how);
        r.Add(words, new GridLength(1, GridUnitType.Star));
        return r;
    }

    /// A drop row with files held over it that it takes: filled in the accent's soft tint; `on` false, as it was.
    public void Light(bool on)
    {
        if (on) Background = Theme.P.AccentSoft;
        else Paint();
    }

    /// A hidden block's card under "+ 블록 추가": its glyph, its name and what it shows, a + at the end; outlined, filled
    /// when hovered or selected. Pressed it adds its block, dragged it goes where it is let go (Launcher.HomeDrag.cs).
    /// `aboutLines` above 1 lets the words under the name wrap onto more lines (디자인 실험실's start buttons in a narrow
    /// column), the card as much taller.
    public static Row Card(ResultItem item, int aboutLines = 1)
    {
        var r = new Row(item, CardHeight + (aboutLines - 1) * CardAboutLine) { CornerRadius = Radii.Card(10), BorderBrush = Theme.P.CardLine, BorderThickness = new Thickness(1), Margin = new Thickness(16, 3, 16, 3), Cursor = Cursors.Hand };
        var icon = Icons.Build(item.Icon);
        icon.Margin = new Thickness(0, 0, 12, 0);
        r.Add(icon, GridLength.Auto);
        r.icon = icon;
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        words.Children.Add(Theme.T(item.Title, 13.5, Theme.P.Text, Theme.Medium));
        if (item.Subtitle is { Length: > 0 } subtitle) // a command with no words under its name: the name alone, centred
        {
            var about = Theme.T(subtitle, 12, Theme.P.TextFaint);
            about.Margin = new Thickness(0, 2, 0, 0);
            if (aboutLines > 1)
            {
                about.TextWrapping = TextWrapping.Wrap;
                about.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
                about.LineHeight = CardAboutLine;
                about.MaxHeight = aboutLines * CardAboutLine;
            }
            words.Children.Add(about);
        }
        r.Add(words, new GridLength(1, GridUnitType.Star));
        var plus = Theme.Glyph(G.Add, 11, Theme.P.TextDim);
        plus.Margin = new Thickness(10, 0, 0, 0);
        r.Add(plus, GridLength.Auto);
        return r;
    }

    /// The calculator answer: the expression on the left, the result large on the right.
    public static Row Calc(ResultItem item)
    {
        var r = new Row(item, 96) { CornerRadius = Radii.Card(12), Margin = new Thickness(8, 4, 8, 6), Padding = new Thickness(0) };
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
        var cap2 = Theme.T(item.CalcDetail ?? Tr("결과 · Enter로 복사", "Result · Enter to copy"), 11.5, Theme.P.TextFaint);
        cap2.Margin = new Thickness(0, 4, 0, 0);
        right.Children.Add(cap2);
        Grid.SetColumn(right, 2);
        card.Children.Add(right);
        var frame = new SmoothBorder { Background = Theme.P.Card, BorderBrush = Theme.P.CardLine, BorderThickness = new Thickness(1), CornerRadius = Radii.Card(12), Child = card };
        r.Child = frame;
        r.CalcFrame = frame;
        return r;
    }

    public Border? CalcFrame;
}

internal static class Section2
{
    /// The mark on a header's title when it folds its block (`fold`): 홈 편집's handle tells a press there (a click folds)
    /// from one beside it (Launcher.HomeDrag.cs).
    public static readonly object FoldTag = new();

    /// A list header: the title, a small note on the right and, when given, a ↻ after the note. `fold` (a home block):
    /// a chevron left of the title, and a click on either folds the block or (`folded`) opens it again.
    public static Grid Header(string title, string? note, Action? reload = null, Action? fold = null, bool folded = false)
    {
        var g = new Grid { Margin = new Thickness(22, 12, 22, 5) };
        var name = Theme.T(title, 12, Theme.P.TextDim, Theme.Medium);
        if (fold is null) g.Children.Add(name);
        else
        {
            // the chevron in the margin: the title stays where it is on any home
            var chevron = Theme.Glyph(folded ? G.Right : G.Down, 8.5, Theme.P.TextFaint);
            chevron.VerticalAlignment = VerticalAlignment.Center;
            chevron.Margin = new Thickness(0, 1, 5, 0);
            var toggle = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(-14, 0, 0, 0), Background = Brushes.Transparent, Cursor = Cursors.Hand, ToolTip = folded ? Tr("펼치기", "Expand") : Tr("접기", "Collapse"), Tag = FoldTag };
            toggle.Children.Add(chevron);
            toggle.Children.Add(name);
            toggle.MouseEnter += (_, _) => chevron.Foreground = name.Foreground = Theme.P.Text;
            toggle.MouseLeave += (_, _) =>
            {
                chevron.Foreground = Theme.P.TextFaint;
                name.Foreground = Theme.P.TextDim;
            };
            toggle.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
            toggle.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                fold();
            };
            g.Children.Add(toggle);
        }
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        if (note is not null)
        {
            var n = Theme.T(note, 11.5, Theme.P.TextFaint);
            n.VerticalAlignment = VerticalAlignment.Center;
            right.Children.Add(n);
        }
        if (reload is not null)
        {
            var icon = Theme.Glyph(G.Refresh, 11, Theme.P.TextFaint);
            var b = new Border { Background = Brushes.Transparent, Padding = new Thickness(7, 2, 0, 2), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center, ToolTip = Tr("새로고침", "Refresh"), Child = icon };
            b.MouseEnter += (_, _) => icon.Foreground = Theme.P.Text;
            b.MouseLeave += (_, _) => icon.Foreground = Theme.P.TextFaint;
            b.MouseLeftButtonDown += (_, e) => e.Handled = true; // the search line keeps the focus
            b.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                reload();
            };
            right.Children.Add(b);
        }
        g.Children.Add(right);
        return g;
    }
}
