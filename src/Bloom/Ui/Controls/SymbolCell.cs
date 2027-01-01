using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// One emoji or symbol of a SymbolGrid: the picture on its own, on a plane while it is chosen or under the pointer. It
/// draws itself (no panel, border or image inside), as a screen holds well over a hundred. A button for screen readers,
/// named as its tooltip is.
internal sealed class SymbolCell : FrameworkElement
{
    /// The square an emoji's picture takes (its face ColorEmoji.FaceShare of it, 35 and 37) and a text symbol's size.
    private const double Picture = 45, SymbolText = 26;

    private const double NumberSide = 18, NumberInset = 3, NumberText = 11;

    private readonly ResultItem item;
    private readonly Action<SymbolCell> clicked, menu;
    private (ImageSource? Image, int Pixels, bool Dark) picture;
    private (int Pixels, bool Dark) asked; // what it was last asked for
    private bool chosen, hover, pressed;
    private int? number;

    public SymbolCell(ResultItem item, Action<SymbolCell> clicked, Action<SymbolCell> menu)
    {
        this.item = item;
        this.clicked = clicked;
        this.menu = menu;
        ToolTip = item.Title;
        Cursor = Cursors.Hand;
    }

    /// The device pixels an emoji's picture is drawn at in the cells of the window `on` is in.
    internal static int PicturePixels(Visual on) => BigSymbol.Pixels(on, Picture);

    // Live cells can still receive the first emoji or a replacement at the new scale and theme.
    // A scrolling picture would preserve the blank or stale image instead.
    internal bool ReadyForPicture => IsArrangeValid && (item.Icon is not { Text: not null, Emoji: true }
        || ColorEmoji.Broken || picture.Image is not null && (picture.Pixels, picture.Dark) == asked);

    public bool Chosen
    {
        get => chosen;
        set
        {
            if (chosen == value) return;
            chosen = value;
            InvalidateVisual();
        }
    }

    /// The digit that runs it while Alt is held.
    public int? Number
    {
        get => number;
        set
        {
            if (number == value) return;
            number = value;
            InvalidateVisual();
        }
    }

    /// Asks for its emoji's picture (once it is in the window, whose scale it is drawn for). Asked again with each
    /// drawing: another scale, screen or theme takes another picture, and the one before stands in till that comes.
    public void Load()
    {
        if (item.Icon is not { Text: { } text, Emoji: true } || ColorEmoji.Broken) return;
        var now = (PicturePixels(this), Theme.P.Dark);
        if (asked == now) return;
        asked = now;
        if (ColorEmoji.TryCached(text, now.Item1, now.Dark, out var drawn)) picture = (drawn, now.Item1, now.Dark);
        else Request(text, now);
    }

    /// As soon as the worker has it.
    private void Request(string text, (int Pixels, bool Dark) now) => Icons.RequestEmoji(text, now.Pixels, now.Dark, drawn =>
    {
        if (asked != now) return; // another one was asked for since
        picture = (drawn, now.Pixels, now.Dark);
        InvalidateVisual();
    });

    protected override void OnRender(DrawingContext dc)
    {
        Load();
        var box = new Rect(0, 0, ActualWidth, ActualHeight);
        var plane = SmoothBorder.Shape(box, Radii.Row);
        dc.DrawGeometry(chosen ? Theme.P.Selected : hover ? Theme.P.Hover : Brushes.Transparent, null, plane);
        if (chosen) SelectedTone.Outline(dc, RenderSize, Radii.Row);
        if (picture.Image is { } drawn) Sharp(dc, drawn, box, Picture, picture.Pixels);
        else if (item.Icon is { Text: { } text } icon && (!icon.Emoji || ColorEmoji.Broken))
        {
            var words = Words(text, icon.Emoji ? Icons.EmojiFont : Theme.Sans, SymbolText, Theme.P.Text);
            dc.DrawText(words, new Point((box.Width - words.Width) / 2, (box.Height - words.Height) / 2));
        }
        if (number is not { } digit) return;
        var cap = new Rect(box.Right - NumberSide - NumberInset, NumberInset, NumberSide, NumberSide);
        var key = SmoothBorder.Shape(cap, Radii.Key);
        dc.DrawGeometry(Theme.P.Solid, null, key); // the cap's own fill is thin, and a picture may reach under it
        dc.DrawGeometry(Theme.P.Key, null, key);
        var mark = Words(digit.ToString(CultureInfo.InvariantCulture), Theme.Sans, NumberText, Theme.P.TextDim);
        dc.DrawText(mark, new Point(cap.X + (cap.Width - mark.Width) / 2, cap.Y + (cap.Height - mark.Height) / 2));
    }

    /// A picture `size` large, drawn at `pixels`, in the middle of the cell on whole device pixels, one of the picture's
    /// to each, so it stays as sharp as it was drawn (one drawn for another scale keeps its size, till the right one is
    /// there).
    private static void Sharp(DrawingContext dc, ImageSource picture, Rect box, double size, int pixels)
    {
        double perPixel = size / pixels;
        double side = picture is System.Windows.Media.Imaging.BitmapSource b ? b.PixelWidth * perPixel : size;
        dc.DrawImage(picture, new Rect(Math.Round((box.Width - side) / 2 / perPixel) * perPixel, Math.Round((box.Height - side) / 2 / perPixel) * perPixel, side, side));
    }

    private FormattedText Words(string text, FontFamily face, double size, Brush ink) =>
        new(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(face, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal), size, ink, null, TextFormattingMode.Display, VisualTreeHelper.GetDpi(this).PixelsPerDip);

    protected override void OnMouseEnter(MouseEventArgs e)
    {
        hover = true;
        InvalidateVisual();
    }

    protected override void OnMouseLeave(MouseEventArgs e)
    {
        hover = pressed = false;
        InvalidateVisual();
    }

    protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e) => pressed = true;

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e)
    {
        bool mine = pressed; // a press that began elsewhere is not a click here
        pressed = false;
        e.Handled = true;
        if (mine) clicked(this);
    }

    protected override void OnMouseRightButtonUp(MouseButtonEventArgs e)
    {
        e.Handled = true;
        menu(this);
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

    private sealed class Peer(SymbolCell cell) : FrameworkElementAutomationPeer(cell), IInvokeProvider
    {
        protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Button;

        protected override string GetClassNameCore() => "Button";

        protected override string GetNameCore() => cell.item.Title;

        public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Invoke ? this : base.GetPattern(pattern);

        public void Invoke() => cell.Dispatcher.BeginInvoke(() => cell.clicked(cell)); // after UI Automation's call returns, as a click's work runs
    }
}
