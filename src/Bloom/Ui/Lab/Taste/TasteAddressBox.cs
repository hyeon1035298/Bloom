using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The address of the site to take a style from: a globe, a box with a hint, Enter starts. Grows to the room it is given.
internal sealed class TasteAddressBox : SmoothBorder
{
    private const string Example = "https://example.com";

    private readonly TextBox box;
    private readonly TextBlock hint = Theme.T(Example, 13, Theme.P.TextFaint, Theme.Regular, false);

    /// The text changed (typed, pasted or set).
    public event Action? Edited;

    /// Enter was pressed in the box.
    public event Action? Submitted;

    public TasteAddressBox()
    {
        Background = Theme.P.Well;
        Role = () => Radii.Control(8, 30);
        Height = 30;
        Padding = new Thickness(10, 0, 10, 0);
        Cursor = Cursors.IBeam;
        var glyph = Theme.Glyph(G.Globe, 12, Theme.P.TextFaint);
        glyph.Margin = new Thickness(0, 0, 8, 0);
        box = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = 13,
            FontWeight = Theme.Regular,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Template = Launcher.BareTextBox(),
        };
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Center;
        var field = new Grid();
        field.Children.Add(hint);
        field.Children.Add(box);
        var row = new Grid();
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(field, 1);
        row.Children.Add(glyph);
        row.Children.Add(field);
        Child = row;
        box.TextChanged += (_, _) =>
        {
            hint.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            Edited?.Invoke();
        };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter) return;
            Submitted?.Invoke();
            e.Handled = true;
        };
        MouseLeftButtonDown += (_, e) =>
        {
            if (!box.IsEnabled) return;
            box.Focus();
            e.Handled = true;
        };
    }

    public string Text
    {
        get => box.Text.Trim();
        set => box.Text = value;
    }

    /// The address as the browser takes it, or null when the box holds none.
    public string? Address => TasteMedia.Address(Text);

    /// The box can no longer be typed in (a run began).
    public void Lock(bool locked)
    {
        box.IsEnabled = !locked;
        Opacity = locked ? 0.6 : 1;
    }

    public void FocusBox() => box.Focus();
}
