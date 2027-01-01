using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Search;

namespace Bloom.Ui;

/// A tile of 홈 편집's drawer: a card with the picture of what it stands for, or a sign where there is none, and the name
/// under it. The card is there at once and the picture comes to it (HomePictures). A block's tile has a small mark in its
/// corner, + for one that can be put in and ✓ for one that is on; a home's (`home`) is larger and has none.
internal sealed class DrawerTile : Grid
{
    /// Between two tiles. Each one's area takes half of it on either side, so that the pointer is always on one of them.
    public const double Gap = 14;

    /// A block's card, and a home's: at least as wide as a block's where they are all in sight side by side, and this wide
    /// where the row turns (DrawerRow).
    private const double Wide = 176, High = 104, HomeHigh = 152;
    public const double HomeLeast = Wide, HomeTurned = 224;

    /// … and how high in the upright drawer, where two of them share its width.
    public const double HomeUpright = 118;

    private const double NameSize = TextSize.Aside, NameAbove = 8, NameHigh = 20, MarkIn = 5, SignSize = 26, Outline = 2;

    /// Where a picture of rows begins whose first words stand clear of the mark (a row's own room above them counts).
    private const double UnderMark = MarkIn + TaskbarEditMark.Across - 5;

    /// How far to the left of the middle a block's picture lies, so that the ends of its rows stand clear of the mark.
    private const double Aside = 7;

    /// The least a tile takes of the row's width.
    public const double Least = Wide + Gap;

    /// How high a block's tile is with its name.
    public const double Whole = High + NameAbove + NameHigh, Row = 142, HomeWhole = HomeHigh + NameAbove + NameHigh, HomeRow = HomeUpright + NameAbove + NameHigh + Row - Whole;

    private readonly InvokeBorder card;
    private readonly Grid face = new();
    private readonly Image image = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly TextBlock name;
    private readonly char? sign;
    private readonly bool home;
    private readonly Action press;
    private bool held, lit, over, down;

    /// `shows`: the id of its picture; without one its card has `sign`. `mark`: + or ✓.
    public DrawerTile(string id, string label, Action press, string? shows = null, char? sign = null, char? mark = null, bool home = false)
    {
        (Id, Shows, this.press, this.sign, this.home) = (id, shows, press, sign, home);
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        face.Children.Add(image);
        if (sign is { } glyph) face.Children.Add(Theme.Glyph(glyph, SignSize, Theme.P.TextDim));
        face.SizeChanged += (_, e) => face.Clip = SmoothBorder.Shape(new Rect(e.NewSize), card!.CornerRadius);
        var inside = new Grid { Children = { face } };
        if (mark is { } corner)
            inside.Children.Add(new TaskbarEditMark(corner) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, MarkIn, MarkIn, 0) });
        card = new InvokeBorder(press) { Child = inside, Height = home ? HomeHigh : High, CornerRadius = Radii.Raised, Margin = new Thickness(Gap / 2, 0, Gap / 2, 0) };
        card.TakeKeyboard();
        IsKeyboardFocusWithinChanged += (_, _) => Paint();
        AutomationProperties.SetName(card, label);
        if (mark == G.Check) AutomationProperties.SetItemStatus(card, Tr("켜짐", "On"));
        name = Theme.T(label, NameSize, Theme.P.TextDim);
        name.Height = NameHigh;
        name.TextAlignment = TextAlignment.Center;
        name.Margin = new Thickness(Gap / 2, NameAbove, Gap / 2, 0);
        SetRow(name, 1);
        Children.Add(card);
        Children.Add(name);
        CardWidth = Wide;
        Paint();
    }

    public string Id { get; }

    /// The id of the picture it shows.
    public string? Shows { get; }

    /// Whether it stands for a whole home, which shares the row's width with the others.
    public bool IsHome => home;

    public double CardWidth
    {
        get => card.Width;
        set
        {
            card.Width = value;
            image.Width = value; // the picture is as wide as the card
            Width = value + Gap;
        }
    }

    public double CardHigh
    {
        set => card.Height = value;
    }

    public Size CardSize => new(card.Width, card.Height);

    /// Its picture: a home's from the card's top, a block's a little to the left and in its middle, or lower as far as it
    /// goes, so that the mark does not cover the end of its first row.
    public void Show(HomePicture picture)
    {
        image.Source = picture.Image;
        double left = home || picture.Image is not BitmapSource b ? 0 : Math.Max(0, High - CardWidth * b.PixelHeight / b.PixelWidth);
        double aside = home ? 0 : Aside;
        image.Margin = new Thickness(-aside, Math.Max(left / 2, Math.Min(UnderMark, left - MarkIn)), aside, 0);
    }

    /// What it stands for is held over the home: its place stays, empty.
    public bool Held
    {
        set
        {
            held = value;
            Paint();
        }
    }

    /// Its home is the one shown above.
    public bool Lit
    {
        set
        {
            lit = value;
            Paint();
        }
    }

    public bool TakeFocus()
    {
        BringIntoView();
        return card.Focus();
    }

    /// Its card once more, for the pointer to take along.
    public SmoothBorder Copy()
    {
        var shows = new Grid { Clip = SmoothBorder.Shape(new Rect(CardSize), card.CornerRadius), Children = { new Image { Source = image.Source, Width = image.Width, Margin = image.Margin, VerticalAlignment = image.VerticalAlignment } } };
        if (sign is { } glyph) shows.Children.Add(Theme.Glyph(glyph, SignSize, Theme.P.TextDim));
        return new SmoothBorder { Width = card.Width, Height = card.Height, CornerRadius = card.CornerRadius, Background = Theme.P.Raised, Child = shows };
    }

    private void Paint()
    {
        card.BorderThickness = new Thickness(Outline);
        // a home's blocks are cards: they lie on the ground they have in the launcher
        card.BorderBrush = over || IsKeyboardFocusWithin ? Theme.P.Accent : held ? Theme.P.EdgeStrong : home ? Theme.P.Line : Brushes.Transparent;
        card.Background = held ? null : home ? Theme.P.Solid : lit ? Theme.P.SegOn : over ? Theme.P.Hover : Theme.P.Card;
        ((UIElement)card.Child).Visibility = held ? Visibility.Hidden : Visibility.Visible;
        name.Foreground = held ? Theme.P.TextFaint : lit || over ? Theme.P.Text : Theme.P.TextDim;
        name.FontWeight = lit ? Theme.Semi : Theme.Regular;
    }

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        base.OnMouseEnter(e);
        over = true;
        Paint();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        base.OnMouseLeave(e);
        over = down = false;
        Paint();
    }

    // a click is a press and a release both on it; a tile that can be dragged takes both for itself (Launcher.WireCard)
    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonDown(e);
        down = e.Handled = true;
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        base.OnMouseLeftButtonUp(e);
        if (!down) return;
        down = false;
        e.Handled = true;
        press();
    }
}
