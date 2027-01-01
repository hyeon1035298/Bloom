using System;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;

namespace Bloom.Ui;

/// A part of the taskbar on 작업표시줄 꾸미기's card: a picture of it as the taskbar draws it over its name, a check in the
/// corner while it is there, a + while it is not.
internal sealed class TaskbarEditTile : TaskbarPieceButton
{
    private const double High = 92, NameHigh = 20, NameSize = TextSize.Row, Check = 12;

    private readonly Border picture = new() { IsHitTestVisible = false };
    private readonly TaskbarEditMark plus = new(G.Add) { HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 7, 7, 0) };
    private readonly TextBlock check = Theme.Glyph(G.Check, Check, Theme.P.Text);
    private string? drawn;

    public TaskbarEditTile(string label, Action press) : base(label, NameSize, press)
    {
        Height = High;
        Role = () => Radii.Raised;
        Words.TextTrimming = TextTrimming.CharacterEllipsis;
        picture.VerticalAlignment = VerticalAlignment.Center;
        picture.HorizontalAlignment = HorizontalAlignment.Center;
        picture.Margin = new Thickness(0, 6, 0, 0);
        check.HorizontalAlignment = HorizontalAlignment.Right;
        check.VerticalAlignment = VerticalAlignment.Top;
        check.Margin = new Thickness(0, 11, 12, 0);
        var name = new Border { Child = Words, Height = NameHigh, Margin = new Thickness(8, 0, 8, 8), VerticalAlignment = VerticalAlignment.Bottom };
        var all = new Grid();
        all.RowDefinitions.Add(new RowDefinition());
        all.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        Grid.SetRow(name, 1);
        Grid.SetRowSpan(plus, 2);
        Grid.SetRowSpan(check, 2);
        foreach (var e in new UIElement[] { picture, name, plus, check }) all.Children.Add(e);
        Child = all;
        Ready();
    }

    /// Its picture, drawn again when `look` says that it has another one now.
    public void Show(string look, Func<FrameworkElement> draw)
    {
        if (look == drawn) return;
        drawn = look;
        picture.Child = draw();
    }

    protected override void Paint()
    {
        base.Paint();
        plus.Visibility = On ? Visibility.Collapsed : Visibility.Visible;
        check.Visibility = On ? Visibility.Visible : Visibility.Collapsed;
    }
}
