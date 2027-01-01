using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// 대화 찾기 at the head of the chat window's side: a line like its neighbours until it is pressed (or Ctrl+F), then the
/// field that filters the list, in the line's own place. Left empty it is a line again.
internal sealed class SideFind : Grid
{
    private readonly SideRow line;
    private readonly SmoothBorder well;
    private readonly TextBlock lineWords, hint;

    /// `tools`: at the field's end (선택).
    public SideFind(FrameworkElement tools)
    {
        lineWords = SideRow.Title("");
        line = new SideRow(Theme.Glyph(G.Search, SideSpace.Mark, Theme.P.TextDim), lineWords);
        line.TakeKeyboard(Open);
        line.MouseLeftButtonUp += (_, e) =>
        {
            Open();
            e.Handled = true;
        };
        Children.Add(line);

        Box = new TextBox
        {
            FontFamily = Theme.Sans,
            FontSize = SideSpace.Words,
            Foreground = Theme.P.Text,
            CaretBrush = Theme.P.Accent,
            SelectionBrush = Theme.P.Selection,
            SelectionOpacity = 1,
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(0),
            VerticalAlignment = VerticalAlignment.Center,
            Padding = new Thickness(0),
            Margin = new Thickness(-CaretRoom, 0, 0, 0), // its words start where the line's do
            Template = Launcher.BareTextBox(),
        };
        hint = SideRow.Title("", Theme.P.TextFaint);
        hint.IsHitTestVisible = false;
        hint.VerticalAlignment = VerticalAlignment.Center;
        Box.TextChanged += (_, _) => hint.Visibility = Box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;

        var cells = new Grid();
        var leadColumn = new ColumnDefinition { Width = new GridLength(SideSpace.Lead + SideSpace.Gap) };
        cells.ColumnDefinitions.Add(leadColumn);
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        var glyph = Theme.Glyph(G.Search, SideSpace.Mark, Theme.P.TextDim);
        glyph.HorizontalAlignment = HorizontalAlignment.Center;
        var lead = new Border { Width = SideSpace.Lead, HorizontalAlignment = HorizontalAlignment.Left, Child = glyph };
        cells.Children.Add(lead);
        var words = new Grid();
        words.Children.Add(hint);
        words.Children.Add(Box);
        SetColumn(words, 1);
        cells.Children.Add(words);
        tools.VerticalAlignment = VerticalAlignment.Center;
        SetColumn(tools, 2);
        cells.Children.Add(tools);
        well = ButtonLook.OnFrame(new SmoothBorder
        {
            Height = SideSpace.Row,
            Role = () => Radii.Row,
            Margin = new Thickness(SideSpace.Edge, 0, SideSpace.Edge, 0),
            Padding = new Thickness(SideSpace.Pad - 1, 0, FieldEnd, 0), // the line round it takes the 1
            Cursor = Cursors.IBeam,
            Child = cells,
            Visibility = Visibility.Collapsed,
        });
        well.MouseLeftButtonDown += (_, _) => Box.Focus();
        Box.IsKeyboardFocusedChanged += (_, _) =>
        {
            if (!FramePiece.Are) well.BorderBrush = Box.IsKeyboardFocused ? Theme.P.EdgeStrong : null;
        };
        // Tab from an empty filter reaches its selection button without folding the field away underneath it.
        well.IsKeyboardFocusWithinChanged += (_, e) =>
        {
            if (e.NewValue is false && Box.Text.Length == 0 && Holds?.Invoke() != true) Show(false);
        };
        Children.Add(well);
    }

    /// From the field's end to the button at it.
    private const double FieldEnd = 2;

    /// What a text box keeps clear before its first letter for the cursor.
    public const double CaretRoom = 2;

    public TextBox Box { get; }

    /// Keeps the field open although it is empty and left (rows are being picked with its button).
    public Func<bool>? Holds { get; init; }

    public bool IsOpen => well.Visibility == Visibility.Visible;

    /// The line's words, and the field's while nothing is typed.
    public void Say(string words, string empty, string tip)
    {
        lineWords.Text = words;
        hint.Text = empty;
        AutomationProperties.SetName(Box, empty);
        line.ToolTip = tip;
    }

    /// The field with the cursor in it.
    public void Open()
    {
        Show(true);
        Box.Focus();
        Box.SelectAll();
    }

    /// The line again, with nothing filtered.
    public void Close()
    {
        Show(false);
        if (Box.Text.Length > 0) Box.Clear();
    }

    private void Show(bool open)
    {
        well.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
        line.Visibility = open ? Visibility.Collapsed : Visibility.Visible;
    }
}
