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

/// The pieces the board's floating panels (the work card beside the selection, the chat window) are built from, so
/// both draw the same buttons, chips and fields, and the look of such a panel.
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

    /// A panel floating over the board, in the style shown: the glass menu's opaque fill and rim with its shadow, as
    /// the outline and share popovers have.
    internal static void PaintFloating(SmoothBorder panel)
    {
        MenuCard.Paint(panel);
        if (UiStyle.Dew) panel.LiftDew(DewLook.For(Theme.P.Dark).Menu);
        else panel.LiftMenu();
    }

    /// Where a card made from a panel lands on the board: beside the card it names (`mentionItemId`) when that one is
    /// there, as in the web viewer; else near the middle of the part of the board in sight (left of the chat while it is
    /// open), each one after the first (`nth`) a step down and right of the last so they do not cover one another.
    internal static Point SendTarget(BoardUiState state, DependencyObject from, int nth, string? mentionItemId = null)
    {
        const double Step = 22, Cascade = 6, Beside = 24;
        if (state.FindLiveItem(mentionItemId) is { } named) return new Point(Math.Round(named.X + named.W + Beside), Math.Round(named.Y));
        Rect sight = Sight(state, from);
        double shift = (nth % Cascade) * Step;
        return new Point(Math.Round(sight.X + (sight.Width / 2) - 110 + shift), Math.Round(sight.Y + (sight.Height / 2) - 70 + shift));
    }

    /// The part of the board in sight, in board coordinates: the window's board below its header, left of the chat while
    /// that is open.
    internal static Rect Sight(BoardUiState state, DependencyObject from)
    {
        const double FallbackWidth = 960, FallbackHeight = 640;
        double width = FallbackWidth, height = FallbackHeight;
        if (Window.GetWindow(from) is { } window && window.ActualWidth > 0 && window.ActualHeight > 0)
        {
            // the window's content is drawn at Bloom's scale (Theme.Scaled): its own measures are the window's over that
            double scale = Math.Max(0.1, Theme.Scale);
            width = Math.Max(200, (window.ActualWidth / scale) - (state.ChatOpen ? BoardChatBubble.KeptWidth + (Gap * 2) : 0));
            height = Math.Max(200, (window.ActualHeight / scale) - BoardHeaderBar.BarHeight);
        }
        return state.Viewport.ScreenToWorld(new Rect(0, 0, width, height));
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

    /// A square button with one icon; `name` is its tooltip and what a screen reader says.
    internal static SmoothBorder IconButton(char glyph, string name, Action click, double size = 28, double glyphSize = 13, Brush? ink = null)
    {
        var b = new SmoothBorder
        {
            Width = size,
            Height = size,
            CornerRadius = Radii.Control(7, size),
            Background = Brushes.Transparent,
            Cursor = Cursors.Hand,
            Child = Theme.Glyph(glyph, glyphSize, ink ?? Theme.P.TextDim),
            ToolTip = name,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(b, name);
        b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
        b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    /// A button with words (and an icon before them): plain, the accent, or the red of what cannot be undone. A button to
    /// UI Automation too (InvokeBorder), so screen readers can find and press it.
    internal static SmoothBorder TextButton(string label, Action click, char glyph = '\0', ButtonTone tone = ButtonTone.Plain)
    {
        Brush ink = tone switch { ButtonTone.Accent => Theme.P.AccentInk, ButtonTone.Danger => Theme.P.DangerInk, _ => Theme.P.Text };
        var text = Theme.T(label, 12, ink, Theme.Medium, false);
        text.HorizontalAlignment = HorizontalAlignment.Center;
        UIElement child = text;
        if (glyph != '\0')
        {
            var icon = Theme.Glyph(glyph, 11, ink);
            icon.Margin = new Thickness(0, 0, 6, 0);
            var both = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center };
            both.Children.Add(icon);
            both.Children.Add(text);
            child = both;
        }
        var b = new InvokeBorder(click)
        {
            Child = child,
            Height = 28,
            Padding = new Thickness(11, 0, 11, 0),
            CornerRadius = Radii.Control(7, 28),
            Cursor = Cursors.Hand,
            HorizontalAlignment = HorizontalAlignment.Left,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(b, label);
        switch (tone)
        {
            case ButtonTone.Accent:
                b.Background = Theme.P.Accent;
                break;
            case ButtonTone.Danger:
                b.Background = Theme.P.DangerFill;
                break;
            default:
                ButtonLook.Apply(b);
                break;
        }
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    /// A choice among a few (a view filter, an export format, 압정): lit in the accent's soft shade while it is on.
    internal static SmoothBorder ToggleChip(string label, bool on, Action click, char glyph = '\0')
    {
        Brush ink = on ? Theme.P.AccentText : Theme.P.TextDim;
        var text = Theme.T(label, 11.5, ink, Theme.Medium, false);
        UIElement child = text;
        if (glyph != '\0')
        {
            var icon = Theme.Glyph(glyph, 11, ink);
            icon.Margin = new Thickness(0, 0, 5, 0);
            var both = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            both.Children.Add(icon);
            both.Children.Add(text);
            child = both;
        }
        var b = new SmoothBorder
        {
            Child = child,
            Height = 26,
            Padding = new Thickness(9, 0, 9, 0),
            CornerRadius = Radii.Control(7, 26),
            BorderThickness = new Thickness(1),
            BorderBrush = on ? Theme.P.AccentSoft : Theme.P.Edge,
            Background = on ? Theme.P.AccentSoft : Brushes.Transparent,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(b, label);
        AutomationProperties.SetItemStatus(b, on ? Tr("선택됨", "Selected") : "");
        if (!on)
        {
            b.MouseEnter += (_, _) => b.Background = Theme.P.Hover;
            b.MouseLeave += (_, _) => b.Background = Brushes.Transparent;
        }
        b.MouseLeftButtonUp += (_, e) =>
        {
            click();
            e.Handled = true;
        };
        return b;
    }

    /// A button that takes no clicks for now, drawn faint.
    internal static void SetEnabled(UIElement button, bool on)
    {
        button.IsHitTestVisible = on;
        button.Opacity = on ? 1 : 0.45;
    }

    /// A small label on a fill (a role, a state, a count).
    internal static SmoothBorder Pill(string text, Brush ink, Brush fill, bool mono = false)
    {
        var words = Theme.T(text, 11, ink, Theme.Medium, false);
        if (mono) words.FontFamily = Theme.Mono;
        return new SmoothBorder
        {
            Child = words,
            Background = fill,
            CornerRadius = Radii.Control(6),
            Padding = new Thickness(7, 2, 7, 3),
            VerticalAlignment = VerticalAlignment.Center,
            HorizontalAlignment = HorizontalAlignment.Left,
        };
    }

    /// A section's title, with a faint note at its right end.
    internal static Grid Section(string title, string? extra = null)
    {
        var row = new Grid { Margin = new Thickness(0, 18, 0, 8) };
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.Children.Add(Theme.T(title, 11.5, Theme.P.TextFaint, Theme.Medium));
        if (extra is not null)
        {
            var note = Theme.T(extra, 11, Theme.P.TextFaint, Theme.Regular, false);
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
            FontSize = 12.5,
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

    /// The sunken field round a text box; a click on its rim puts the caret in the box. `content` is what the field
    /// holds when that is more than the box (the box over its hint).
    internal static SmoothBorder Well(TextBox box, bool multiline = false, UIElement? content = null)
    {
        var well = new SmoothBorder
        {
            Background = Theme.P.Well,
            CornerRadius = multiline ? Radii.Card(8) : Radii.Control(8),
            Padding = new Thickness(10, 6, 10, 7),
            Cursor = Cursors.IBeam,
            Child = content ?? box,
        };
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

    /// What a card is called in a title, a chip and an @mention: its own words when it has some, its kind otherwise.
    internal static string CardLabel(BoardItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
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
        if (own.Length > 0) return own;
        string kind = KindLabel(item.Kind);
        return item.Kind == BoardItemKind.ColorToken && FirstLine(item.ColorToken?.SeedHex) is { Length: > 0 } hex ? kind + " " + hex : kind;
    }

    private static string FirstLine(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return "";
        foreach (string raw in text.Split('\n'))
        {
            string line = raw.Trim();
            if (line.Length == 0) continue;
            if (line.Length <= MaxLabelLength) return line;
            int cut = char.IsHighSurrogate(line[MaxLabelLength - 1]) ? MaxLabelLength - 1 : MaxLabelLength;
            return line[..cut].TrimEnd();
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
