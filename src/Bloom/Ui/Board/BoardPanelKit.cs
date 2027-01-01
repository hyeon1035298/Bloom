using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Board.Core;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui.Board;

/// The pieces the board's panels (the work card beside the selection, the chat column, the list) are built from, so
/// all draw the same buttons, chips and fields, and the look of a panel that floats over the board.
internal static class BoardPanelKit
{
    /// The work card's width.
    public const double PanelWidth = 304;

    /// How far a panel's content sits in from its edges.
    internal const double Inset = 14;

    /// The room a work card's content has across (the line round the card on both sides).
    internal const double ContentWidth = PanelWidth - (Inset * 2) - 2;

    /// How far a floating panel keeps from the board's edges, and the work card from the cards it belongs to.
    internal const double Gap = 12;

    private const int MaxLabelLength = 28;

    private const double ChipHeight = 28, ChipWords = TextSize.Aside;

    /// A panel floating over the board, in the style shown: the glass menu's opaque fill and rim with its shadow, as
    /// the outline and share popovers have.
    internal static void PaintFloating(SmoothBorder panel)
    {
        MenuCard.Paint(panel);
        panel.LiftMenu();
    }

    /// Where a card made from a panel lands on the board: beside the card it names (`mentionItemId`) when that one is
    /// there, as in the web viewer; else near the middle of the part of the board in sight, each one after the first
    /// (`nth`) a step down and right of the last so they do not cover one another.
    internal static Point SendTarget(BoardUiState state, int nth, string? mentionItemId = null)
    {
        const double Step = 22, Cascade = 6, Beside = 24;
        if (state.FindLiveItem(mentionItemId) is { } named) return new Point(Math.Round(named.X + named.W + Beside), Math.Round(named.Y));
        Rect sight = Sight(state);
        double shift = (nth % Cascade) * Step;
        return new Point(Math.Round(sight.X + (sight.Width / 2) - 110 + shift), Math.Round(sight.Y + (sight.Height / 2) - 70 + shift));
    }

    /// The part of the board in sight, in board coordinates; a view of an ordinary size before the board is laid out.
    internal static Rect Sight(BoardUiState state)
    {
        const double FallbackWidth = 960, FallbackHeight = 640;
        Size view = state.ViewSize;
        if (view.Width < 1 || view.Height < 1) view = new Size(FallbackWidth, FallbackHeight);
        return state.Viewport.ScreenToWorld(new Rect(view));
    }

    // ── what the panels are built from ──────────────────────────────────────────────────────────

    internal static SolidColorBrush Frozen(Color color)
    {
        var brush = new SolidColorBrush(color);
        brush.Freeze();
        return brush;
    }

    /// The words that read on `ground`: Bloom's off-white or its near-black, whichever stands out more.
    internal static Color InkOn(Color ground)
    {
        Color dark = Color.FromRgb(0x18, 0x18, 0x1B);
        return ColorBook.Contrast(Palette.OffWhite, ground) >= ColorBook.Contrast(dark, ground) ? Palette.OffWhite : dark;
    }

    /// A square button with one icon, bare on what is under it; `name` is its tooltip and what a screen reader says.
    internal static SmoothBorder IconButton(char glyph, string name, Action click, double size = 28, double glyphSize = 13, Brush? ink = null)
    {
        var b = new InvokeBorder(click)
        {
            Width = size,
            Height = size,
            Child = Theme.Glyph(glyph, glyphSize, ink ?? Theme.P.TextDim),
            ToolTip = name,
            VerticalAlignment = VerticalAlignment.Center,
        };
        b.Role = () => Radii.Control(b.Height);
        AutomationProperties.SetName(b, name);
        b.TakePointer(plane: true);
        b.TakeKeyboard();
        return b;
    }

    /// A button with words (and an icon before them): plain, the accent, or the red of what cannot be undone.
    internal static SmoothBorder TextButton(string label, Action click, char glyph = '\0', ButtonTone tone = ButtonTone.Plain)
    {
        var b = (InvokeBorder)ActionButton.Make(label, tone, click);
        b.Margin = default;
        b.HorizontalAlignment = HorizontalAlignment.Left;
        b.VerticalAlignment = VerticalAlignment.Center;
        if (glyph != '\0' && b.Child is TextBlock words)
        {
            b.Child = null;
            b.Child = Led(glyph, 13, 7, words);
        }
        b.TakeKeyboard();
        return b;
    }

    /// The step at the head of a list, as wide as the list, that adds to it.
    internal static SmoothBorder AddStep(string label, Action click)
    {
        var b = (InvokeBorder)ActionButton.Step(label, click, ButtonTone.Plain);
        if (b.Child is TextBlock words)
        {
            b.Child = null;
            b.Child = Led(G.Add, 13, 8, words);
        }
        b.TakeKeyboard();
        return b;
    }

    /// A choice among a few (a view filter, an export format, 고정): a plane of its own, while it is on a stronger one with
    /// bold words, as the two planes are close to each other in 글래스.
    internal static SmoothBorder ToggleChip(string label, bool on, Action click, char glyph = '\0')
    {
        var words = Theme.Label(label, ChipWords, on ? Theme.P.Text : Theme.P.TextDim, on ? Theme.Semi : Theme.Regular, inBorder: true);
        words.MinWidth = Math.Ceiling(TextWidth.Of(label, ChipWords, Theme.Semi)); // its neighbours stay where they are
        words.TextAlignment = TextAlignment.Center;
        var b = new InvokeBorder(click)
        {
            Child = glyph == '\0' ? words : Led(glyph, 12, 6, words),
            Role = () => Radii.Control(ChipHeight),
            Height = ChipHeight,
            Padding = new Thickness(10, 0, 10, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsOn = () => on,
        };
        AutomationProperties.SetName(b, label);
        AutomationProperties.SetItemStatus(b, on ? Tr("선택됨", "Selected") : "");
        if (on) ButtonLook.OnPlane(b);
        else ButtonLook.Apply(b);
        b.TakePointer();
        b.TakeKeyboard();
        return b;
    }

    /// A button's words with an icon of their ink before them.
    private static StackPanel Led(char glyph, double size, double gap, TextBlock words)
    {
        var icon = Theme.Glyph(glyph, size, words.Foreground);
        icon.Margin = new Thickness(0, 0, gap, 0);
        var both = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        both.Children.Add(icon);
        both.Children.Add(words);
        return both;
    }

    /// A button that takes no clicks and no keys for now, drawn faint.
    internal static void SetEnabled(UIElement button, bool on)
    {
        button.IsEnabled = button.IsHitTestVisible = on;
        button.Opacity = on ? 1 : ButtonLook.Unusable;
    }

    /// A small label on a fill (a role, a state, a count).
    internal static SmoothBorder Pill(string text, Brush ink, Brush fill, bool mono = false)
    {
        const double Tall = 20;
        var words = Theme.Label(text, 11.5, ink, inBorder: true);
        if (mono) words.FontFamily = Theme.Mono;
        return new SmoothBorder
        {
            Child = words,
            Background = fill,
            Role = () => Radii.Control(Tall),
            Height = Tall,
            Padding = new Thickness(7, 0, 7, 0),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
    }

    /// Something named in passing (a card, a source) on a small plane of its own; `press` makes it a button.
    internal static SmoothBorder Chip(UIElement content, Action? press, double height = ChipHeight)
    {
        var chip = press is null ? new SmoothBorder() : new InvokeBorder(press);
        chip.Child = content;
        chip.Role = () => Radii.Control(height);
        chip.Height = height;
        chip.Padding = new Thickness(10, 0, 12, 0);
        chip.HorizontalAlignment = HorizontalAlignment.Left;
        ButtonLook.Apply(chip, hover: press is not null);
        if (chip is InvokeBorder button)
        {
            button.TakePointer();
            button.TakeKeyboard();
        }
        return chip;
    }

    /// A section's title, with a faint note at its right end.
    internal static Grid Section(string title, string? extra = null)
    {
        var row = new Grid { Margin = new Thickness(0, 18, 0, 8), MinHeight = 22 };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Theme.T(title, 14, Theme.P.Text, Theme.Semi));
        if (extra is not null)
        {
            var note = Theme.T(extra, TextSize.Aside, Theme.P.TextFaint, Theme.Regular, false);
            Grid.SetColumn(note, 1);
            row.Children.Add(note);
        }
        return row;
    }

    /// Words that wrap. `keepWords` keeps Korean words whole at the line's end: for Bloom's own sentences only, never
    /// for text the user wrote and may copy.
    internal static TextBlock Wrapped(string text, double size, Brush ink, bool keepWords = false, FontWeight? weight = null)
    {
        var t = Theme.T(keepWords ? Hangul.KeepAll(text) : text, size, ink, weight ?? Theme.Regular, false);
        t.TextWrapping = TextWrapping.Wrap;
        t.VerticalAlignment = VerticalAlignment.Top;
        return t;
    }

    /// A bare text box in Bloom's colours, to sit in a Well.
    internal static TextBox TextInput(string text, bool multiline, bool mono = false)
    {
        var box = new TextBox
        {
            Text = text,
            FontFamily = mono ? Theme.Mono : Theme.Sans,
            FontSize = 14,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            Padding = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            AcceptsReturn = multiline,
            TextWrapping = multiline ? TextWrapping.Wrap : TextWrapping.NoWrap,
            Template = Launcher.BareTextBox(),
        };
        // A text box takes every turn of the wheel over it, also when it has nothing (more) to scroll, and the pane
        // under the pointer would stand still: such a turn is passed on to what the box sits in.
        box.PreviewMouseWheel += (_, e) =>
        {
            bool more = e.Delta > 0 ? box.VerticalOffset > 0 : box.VerticalOffset + box.ViewportHeight < box.ExtentHeight - 0.5;
            if (more || VisualTreeHelper.GetParent(box) is not UIElement parent) return;
            e.Handled = true;
            parent.RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = UIElement.MouseWheelEvent, Source = box });
        };
        return box;
    }

    /// The field round a text box, its line stronger while the box is typed in: the plate of every field of one line, or a
    /// sunken one for several. A click on its rim puts the caret in the box.
    /// `content` is what the field holds when that is more than the box (the box over its hint).
    internal static SmoothBorder Well(Control box, bool multiline = false, UIElement? content = null)
    {
        var well = new SmoothBorder
        {
            Height = multiline ? double.NaN : FieldPlate.Height,
            Padding = multiline ? new Thickness(10, 7, 10, 8) : new Thickness(10, 0, 10, 0),
            Cursor = Cursors.IBeam,
            Child = content ?? box,
        };
        if (multiline)
        {
            well.Background = Theme.P.SegWell;
            well.BorderThickness = new Thickness(1);
            well.Role = () => Radii.Raised;
            box.IsKeyboardFocusedChanged += (_, _) => well.BorderBrush = box.IsKeyboardFocused ? Theme.P.EdgeStrong : null;
        }
        else FieldPlate.Of(well, box);
        well.MouseLeftButtonDown += (_, e) =>
        {
            if (box.IsKeyboardFocusWithin) return;
            box.Focus();
            Keyboard.Focus(box);
            e.Handled = true;
        };
        return well;
    }

    internal static string KindLabel(BoardItemKind kind) => kind switch
    {
        BoardItemKind.Image => Tr("이미지", "Image"),
        BoardItemKind.ColorToken => Tr("컬러 토큰", "Color token"),
        BoardItemKind.Compare => Tr("비교", "Compare"),
        BoardItemKind.Typo => Tr("타이포 견본", "Type specimen"),
        BoardItemKind.FilePin => Tr("파일", "File"),
        BoardItemKind.Markdown => Tr("마크다운", "Markdown"),
        BoardItemKind.Sticky => Tr("포스트잇", "Sticky note"),
        BoardItemKind.Ui => Tr("라이브 카드", "Live card"),
        _ => Tr("AI 작업", "AI task"),
    };

    /// The kind in a word or two, where it stands beside the card's name.
    internal static string KindWord(BoardItemKind kind) => kind switch
    {
        BoardItemKind.ColorToken => Tr("컬러", "Color"),
        BoardItemKind.Typo => Tr("타이포", "Typography"),
        _ => KindLabel(kind),
    };

    /// Where a colour card's colours come from.
    internal static string ColorSource(ColorSourceMode mode) => mode switch
    {
        ColorSourceMode.Frame => Tr("프레임 팔레트", "From the frame"),
        ColorSourceMode.Selection => Tr("선택한 카드", "From the selection"),
        _ => Tr("시드 색", "Seed color"),
    };

    /// What a card is called in a title, a chip and an @mention: its own words when it has some, its kind otherwise.
    internal static string CardLabel(BoardItem item) => CardLabel(item, full: false);

    /// A name offered to the keyboard or a screen reader must distinguish even identical prefixes.
    internal static string CardLabel(BoardItem item, bool full)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (full && item.Image?.Caption?.Trim() is { Length: > 0 } caption) return caption;
        string own = item.Kind switch
        {
            BoardItemKind.Markdown => FirstLine(item.Markdown?.Title) is { Length: > 0 } title ? title : FirstLine(item.Markdown?.Text?.TrimStart('#', ' ')),
            BoardItemKind.Sticky => FirstLine(item.Sticky?.Text),
            BoardItemKind.FilePin => FirstLine(item.FilePin?.FileName),
            BoardItemKind.Typo => FirstLine(item.Typo?.FontFamily),
            BoardItemKind.AiTask => FirstLine(item.AiTask?.Summary),
            BoardItemKind.Ui => FirstLine(item.Ui?.Title),
            _ => "",
        };
        if (own.Length > 0)
        {
            if (full || own.Length <= MaxLabelLength) return own;
            int cut = char.IsHighSurrogate(own[MaxLabelLength - 1]) ? MaxLabelLength - 1 : MaxLabelLength;
            return own[..cut].TrimEnd();
        }
        string kind = KindLabel(item.Kind);
        return item.Kind == BoardItemKind.ColorToken && FirstLine(item.ColorToken?.SeedHex) is { Length: > 0 } hex ? kind + " " + hex : kind;
    }

    private static string FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        foreach (var raw in text.AsSpan().EnumerateLines())
        {
            var line = raw.Trim();
            if (line.Length > 0) return line.ToString();
        }
        return "";
    }

    /// The two letters of a name on its avatar badge.
    internal static string Initials(string? nick)
    {
        string name = (nick ?? "").Trim();
        if (name.Length == 0) return "?";
        var info = new StringInfo(name);
        return info.SubstringByTextElements(0, Math.Min(2, info.LengthInTextElements)).ToUpperInvariant();
    }

    internal static string BytesLabel(long bytes)
    {
        const double Kb = 1024, Mb = Kb * 1024, Gb = Mb * 1024;
        if (bytes < Kb) return bytes.ToString(CultureInfo.CurrentCulture) + " B";
        if (bytes < Mb) return (bytes / Kb).ToString(bytes < 10 * Kb ? "0.0" : "0", CultureInfo.CurrentCulture) + " KB";
        if (bytes < Gb) return (bytes / Mb).ToString(bytes < 10 * Mb ? "0.0" : "0", CultureInfo.CurrentCulture) + " MB";
        return (bytes / Gb).ToString("0.0", CultureInfo.CurrentCulture) + " GB";
    }

    /// An http or https address as a Uri; null for anything else (a card's source link is opened only when it is one).
    internal static Uri? WebLink(string? url) =>
        Uri.TryCreate((url ?? "").Trim(), UriKind.Absolute, out var uri) && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps) ? uri : null;

    internal static void OpenLink(Uri link) => Launch.Open(link.AbsoluteUri);
}
