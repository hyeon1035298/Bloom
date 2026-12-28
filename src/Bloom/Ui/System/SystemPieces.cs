using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// What the pages of the system window are put together from.
internal static class SystemPieces
{
    /// From a region to the caption under it (CaptionFirst: from the window's head), and from that to its own region.
    private const double CaptionHigh = 18, CaptionOver = 17, CaptionFirst = 3, CaptionUnder = 11;

    private const double RingSize = 14, RingThick = 2, RingGap = 7;

    private const double WordsSize = 13, WordsEnds = 13;

    private const double ButtonHigh = 30, ButtonIn = 13;

    private const double TickBox = 18, TickCorner = TickBox / 3, TickSize = 10, TickGap = 8;

    /// From a region's upper and lower edge to what is seen of a part that takes its whole width.
    private const double PartEnds = 16;

    /// A plane with what belongs together on it. `top`: it lies in the window's upper corners.
    public static SmoothBorder Region(UIElement content, bool top = false) => new()
    {
        Child = content,
        Background = Theme.P.Card,
        Role = () => Radii.Plate(top, top, false, false),
        Margin = new Thickness(0, 0, 0, SystemLines.Gap),
    };

    /// Such a plane with rows on it.
    public static SmoothBorder Rows(UIElement rows, bool top = false)
    {
        var region = Region(rows, top);
        region.Padding = new Thickness(SystemLines.Pad);
        return region;
    }

    /// Rows that stand for themselves (SystemRow.Alone): on one plane, or each on its own.
    public static FrameworkElement Each(IReadOnlyList<SystemRow> rows, bool top = false)
    {
        var list = new StackPanel();
        if (SystemLines.Apart is not { } apart)
        {
            foreach (var row in rows) list.Children.Add(row);
            return Rows(list, top);
        }
        foreach (var row in rows)
        {
            var plane = Region(row);
            plane.Role = () => Radii.Tile;
            if (row != rows[^1]) plane.Margin = new Thickness(0, 0, 0, apart);
            list.Children.Add(plane);
        }
        return list;
    }

    /// A part that takes the whole width of its region.
    public static T Part<T>(T part) where T : PcPartView
    {
        part.Margin = part.Within(PartEnds) with { Left = SystemLines.In, Right = SystemLines.In };
        return part;
    }

    /// The mixer on its region: the first line stands under the middle of the pictures.
    public static PcMixerView Mixer(PcState pc)
    {
        var mixer = new PcMixerView(pc);
        double side = SystemLines.Middle - PcMixerView.Column / 2;
        mixer.Margin = mixer.Within(PartEnds) with { Left = side, Right = side };
        return mixer;
    }

    /// What the region under it is called, and at its end what goes on there. `first`: it is right under the window's head.
    public static DockPanel Caption(string title, FrameworkElement? end = null, bool first = false)
    {
        // the region over it keeps its own gap
        var caption = new DockPanel { Height = CaptionHigh, Margin = new Thickness(SystemLines.In, first ? CaptionFirst : CaptionOver - SystemLines.Gap, SystemLines.In, CaptionUnder) };
        if (end is not null)
        {
            DockPanel.SetDock(end, Dock.Right);
            caption.Children.Add(end);
        }
        caption.Children.Add(Theme.T(title, PcText.Window.Words, Theme.P.TextOnFrame));
        return caption;
    }

    public static WorkRing Ring() => new(RingSize, RingThick, Theme.P.TextDim) { VerticalAlignment = VerticalAlignment.Center };

    /// The end of a caption while what is under it is looked for.
    public static StackPanel Searching()
    {
        var words = Theme.T(SearchWords, PcText.Window.Words, Theme.P.TextOnFrame);
        words.Margin = new Thickness(RingGap, 0, 0, 0);
        return new StackPanel { Orientation = Orientation.Horizontal, Children = { Ring(), words } };
    }

    public static string SearchWords => Tr("찾는 중", "Searching");

    /// Words on a region in the place of what is not there.
    public static TextBlock Words()
    {
        var words = Theme.T("", WordsSize, Theme.P.TextDim, ellipsis: false);
        words.TextWrapping = TextWrapping.Wrap;
        words.Margin = new Thickness(SystemLines.RowIn, WordsEnds, SystemLines.RowIn, WordsEnds);
        return words;
    }

    /// Puts other words there.
    public static void Say(TextBlock paragraph, string words) => paragraph.Text = Hangul.KeepAll(words);

    /// `plane`: it lies on the plane of an opened row.
    public static InvokeBorder Button(string label, Action click, bool primary = false, bool plane = false)
    {
        var button = new InvokeBorder(click)
        {
            Child = Theme.Label(label, WordsSize, primary ? Theme.P.MainInk : Theme.P.Text, Theme.Medium, inBorder: true),
            Role = () => Radii.Control(ButtonHigh),
            Height = ButtonHigh,
            Padding = new Thickness(ButtonIn, 0, ButtonIn, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        AutomationProperties.SetName(button, label);
        if (primary) button.Background = Theme.P.Main;
        else if (plane) ButtonLook.OnPlane(button);
        else ButtonLook.Apply(button);
        return Pressed(button);
    }

    /// A glyph to press in the window's foot.
    public static InvokeBorder Key(char glyph, double size, string name, Action click)
    {
        var key = new InvokeBorder(click)
        {
            Child = Theme.Glyph(glyph, size, Theme.P.TextDim),
            Role = () => Radii.Control(SystemLines.Foot),
            Width = size + 2 * SystemLines.FootIn,
            Height = SystemLines.Foot,
            ToolTip = name,
        };
        return Pressed(key, plane: true);
    }

    /// A small box to tick with what that means beside it, `on` to begin with. `turn` gets how it stands from then on.
    public static InvokeBorder Tick(string label, bool on, Action<bool> turn)
    {
        var box = new SmoothBorder { Width = TickBox, Height = TickBox, CornerRadius = new CornerRadius(TickCorner), VerticalAlignment = VerticalAlignment.Center };
        var words = Theme.T(label, WordsSize, Theme.P.Text);
        words.Margin = new Thickness(TickGap, 0, 0, 0);
        InvokeBorder tick = null!;
        void Show()
        {
            box.Background = on ? Theme.P.Accent : Theme.P.Track;
            box.Child = on ? Theme.Glyph(G.Check, TickSize, Theme.P.AccentInk) : null;
            AutomationProperties.SetName(tick, $"{label}, {(on ? Tr("끄기", "Turn off") : Tr("켜기", "Turn On"))}");
        }
        tick = new InvokeBorder(() =>
        {
            turn(on = !on);
            Show();
        })
        {
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { box, words } },
            Background = System.Windows.Media.Brushes.Transparent, // pressed between them too
            CornerRadius = new CornerRadius(TickCorner),
            VerticalAlignment = VerticalAlignment.Center,
        };
        Show();
        return Pressed(tick);
    }

    private static InvokeBorder Pressed(InvokeBorder button, bool plane = false)
    {
        button.IsEnabledChanged += (_, _) => button.Opacity = button.IsEnabled ? 1 : ButtonLook.Unusable;
        button.TakePointer(plane);
        button.TakeKeyboard();
        return button;
    }
}
