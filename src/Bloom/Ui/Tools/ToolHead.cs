using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using Bloom.Core;

namespace Bloom.Ui;

/// The line along the top of a tool's window: its glyph, its name, the tool's own commands and the window's keys. Each has
/// a place of its own that the others never move: with the name hidden, small or large the head is as high, the glyph and
/// the keys stay where they are and the body starts on the same line.
internal sealed class ToolHead : Grid
{
    public const char Dock = '\uE90D';

    /// Where the name starts. The glyph's middle is half a glyph and its room in from the window's edge.
    private const double NameStart = 34, GlyphMiddle = 19;

    private const double GlyphSize = 15, SmallName = 13, LargeName = 15;

    /// From the name to the first command, and from the last key's box to the window's edge.
    private const double NameEnd = 8, KeysEnd = 5;

    private readonly TextBlock glyph, name;
    private readonly Border lead;
    private HomeHead size = HomeHead.Small;

    public ToolHead(char glyph, string title, FrameworkElement? own, StackPanel keys)
    {
        Height = GlassFrame.HeadHeight;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(NameStart) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        this.glyph = Theme.Glyph(glyph, GlyphSize, Theme.P.TextDim);
        // what is centred between this padding and the name has its middle at GlyphMiddle
        lead = new Border { Padding = new Thickness(2 * GlyphMiddle - NameStart, 0, 0, 0), Child = this.glyph };
        Children.Add(lead);

        name = Theme.Label(title, SmallName, Theme.P.Text, Theme.Medium, ellipsis: true);
        name.Margin = new Thickness(0, 0, NameEnd, 0);
        SetColumn(name, 1);
        Children.Add(name);

        if (own is not null)
        {
            own.VerticalAlignment = VerticalAlignment.Center;
            WindowChrome.SetIsHitTestVisibleInChrome(own, true);
            SetColumn(own, 2);
            Children.Add(own);
        }
        keys.Orientation = Orientation.Horizontal;
        keys.VerticalAlignment = VerticalAlignment.Center;
        keys.Margin = new Thickness(0, 0, KeysEnd, 0);
        SetColumn(keys, 3);
        Children.Add(keys);
    }

    public string Title
    {
        get => name.Text;
        set => name.Text = value;
    }

    /// How the name is shown. Hidden, it keeps its room and is still the window's title.
    public HomeHead Size
    {
        get => size;
        set
        {
            size = value;
            name.FontSize = value == HomeHead.Large ? LargeName : SmallName;
            name.Visibility = value == HomeHead.None ? Visibility.Hidden : Visibility.Visible;
        }
    }

    /// A step back stands in the glyph's place while there is somewhere to go back to; null: the glyph again.
    public void Lead(SmoothBorder? back) => lead.Child = back ?? (UIElement)glyph;

    public bool RoomForKeys(double width) => ActualWidth >= NameStart + width + KeysEnd;

    /// Two overlapping windows. The front one fills when the window stays on top.
    public static SmoothBorder TopKey(System.Action click, out Border front)
    {
        var key = Key(' ', Tr("항상 위", "Always on top"), click);
        front = new Border
        {
            Margin = new Thickness(4, 0, 0, 4),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(1),
            BorderBrush = Theme.P.TextDim,
        };
        key.Child = new Grid
        {
            Width = 14,
            Height = 14,
            Children =
            {
                new System.Windows.Shapes.Path { Data = Geometry.Parse("M 2,4.5 H .5 V 13.5 H 9.5 V 12"), Stroke = Theme.P.TextDim },
                front,
            },
        };
        return key;
    }

    /// One of the window's own keys. They stand side by side with no room between their boxes, as their glyphs have enough.
    public static SmoothBorder Key(char glyph, string tip, System.Action click)
    {
        var key = GlassFrame.HeadButton(glyph, tip, click);
        key.Margin = default;
        key.HorizontalAlignment = HorizontalAlignment.Center;
        if (key is InvokeBorder button) button.TakeKeyboard();
        return key;
    }
}
