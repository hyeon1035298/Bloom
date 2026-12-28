using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// One of an app's open windows in its preview: a still picture of it over its title; a click goes to it. A minimized
/// window, or one no picture can be taken of, has its app's icon in the same place. The picture is asked for once the
/// tile is laid out and let go when it is no longer seen.
internal sealed class WindowTile : SmoothBorder
{
    private const double Pad = 10, IconSize = 44, TitleSize = 13, TitleAbove = 9;

    /// The picture's height of its width, about a screen's.
    private const double PictureShare = 0.55;

    /// Two of an app's in a line, one where they would be narrower than this; between them; and the most of its windows
    /// shown.
    private const double Least = 130;
    private const double Gap = 12;
    public const int Most = 4;

    private readonly SmoothBorder picture = new() { CornerRadius = Radii.Raised, Background = Theme.P.Tile };
    private readonly TextBlock title;
    private (int Wide, int High) asked;

    public ResultItem Item { get; set; } // this moment's: the same tile is kept while it shows the same
    public Action? Clicked, RightClicked;

    private WindowTile(ResultItem item)
    {
        Item = item;
        CornerRadius = Radii.Raised;
        Background = NoteCard.Plane;
        Padding = new Thickness(Pad, Pad, Pad, Pad + 1);
        Cursor = Cursors.Hand;
        ToolTip = item.Title;
        AutomationProperties.SetName(this, item.Title);
        RenderOptions.SetBitmapScalingMode(picture, BitmapScalingMode.HighQuality);
        title = Theme.T(item.Title, TitleSize, Theme.P.Text);
        title.Margin = new Thickness(4, TitleAbove, 4, 0);
        var both = new StackPanel();
        both.Children.Add(picture);
        both.Children.Add(title);
        Child = both;
        if (Minimized) ShowIcon();
        else
        {
            picture.SizeChanged += (_, _) => Ask();
            IsVisibleChanged += (_, _) => Ask();
        }
        MouseEnter += (_, _) => Background = Theme.P.PaneOver;
        MouseLeave += (_, _) => Background = NoteCard.Plane;
        MouseLeftButtonUp += (_, e) =>
        {
            Clicked?.Invoke();
            e.Handled = true;
        };
        MouseRightButtonUp += (_, e) =>
        {
            RightClicked?.Invoke();
            e.Handled = true;
        };
    }

    /// The header over them.
    public static string Title => Tr("열린 창", "Open Windows");

    /// The tiles of `windows` (Engine.FromWindow), `across` in a line, each made known to `made`; `pressed` and `menu` get
    /// the window clicked with the left and the right button.
    public static FrameworkElement Lines(IEnumerable<ResultItem> windows, Action<ResultItem> pressed, Action<ResultItem> menu, Action<WindowTile> made, int across)
    {
        var lines = new EvenGrid(across, Least) { Margin = new Thickness(-Gap / 2, 0, -Gap / 2, -Gap) };
        foreach (var item in windows)
        {
            var tile = new WindowTile(item) { Margin = new Thickness(Gap / 2, 0, Gap / 2, Gap) };
            tile.Clicked = () => pressed(tile.Item);
            tile.RightClicked = () => menu(tile.Item);
            made(tile);
            lines.Children.Add(tile);
        }
        return new Border { Child = lines };
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new InvokeBorder.Peer(this, () => Clicked?.Invoke());

    /// Keep both captions above the fixed steps. Below the icon's height the list scrolls instead.
    public void FitTwoRows(double room)
    {
        title.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        picture.MaxHeight = Math.Max(IconSize, Math.Floor((room - Gap) / 2 - Padding.Top - Padding.Bottom - title.DesiredSize.Height));
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (!double.IsInfinity(constraint.Width)) picture.Height = Math.Round(Math.Max(0, constraint.Width - (2 * Pad)) * PictureShare);
        return base.MeasureOverride(constraint);
    }

    private bool Minimized => Item.Data is OpenWindow { Minimized: true };

    /// The picture for the place it has on the screen, in the screen's own pixels.
    private async void Ask()
    {
        if (!IsVisible)
        {
            asked = default;
            picture.Background = Theme.P.Tile;
            return;
        }
        double pixels = VisualTreeHelper.GetDpi(this).DpiScaleX * Theme.Scale;
        var place = ((int)Math.Round(picture.ActualWidth * pixels), (int)Math.Round(picture.ActualHeight * pixels));
        if (place.Item1 == 0 || place == asked || Item.Data is not OpenWindow window) return;
        asked = place;
        var taken = await WindowPictures.Of(window.Handle, place.Item1, place.Item2);
        if (asked != place) return; // another size since, or no longer seen
        if (taken is null)
        {
            ShowIcon();
            return;
        }
        picture.Child = null;
        var fill = new ImageBrush(taken) { Stretch = Stretch.UniformToFill, AlignmentY = AlignmentY.Top };
        fill.Freeze();
        picture.Background = fill;
    }

    private void ShowIcon()
    {
        var icon = BareIcon.Boxed(Item.Icon, IconSize, IconSize);
        icon.HorizontalAlignment = HorizontalAlignment.Center;
        picture.Child = icon;
    }
}
