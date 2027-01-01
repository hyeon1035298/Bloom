using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Bloom.Ui;

/// A line of a picker (an AI, a model, a folder, a thinking level): what stands before its words, the words, faint ones
/// after them and what is at its end. The chosen one lies on the plane chosen things lie on, and what is on it takes a
/// step with it (SelectedTone); nothing else marks it.
internal sealed class PickerRow : InvokeBorder
{
    /// The words' share of the row when faint ones follow them, so that a long name leaves the path something.
    private const double NameShare = 0.6;

    /// The faint words are smaller: a little lower, they stand on the name's line.
    private const double NoteDrop = 1;

    private readonly Grid cells = new();
    private readonly TextBlock name;
    private readonly bool shared;
    private bool chosen;

    /// What a part of the row that draws itself does as the row is chosen or let go (LevelBars).
    public Action<bool>? Toned;

    /// `tiled`: `lead` is an icon tile (PickerSpace.Tile), not a bare icon.
    public PickerRow(FrameworkElement? lead, string words, Action run, string? note = null, bool tiled = false) : base(run)
    {
        Height = PickerSpace.Row;
        Role = () => Radii.Row;
        Padding = new Thickness(tiled ? PickerSpace.TilePad : PickerSpace.RowPad, 0, PickerSpace.RowEnd, 0);
        Margin = new Thickness(0, 0, 0, PickerSpace.RowGap);
        Background = Brushes.Transparent;
        Cursor = Cursors.Hand;
        TakeKeyboard();
        Tag = run; // Enter runs the row the keyboard is on (T3ModelMenu.HandleKey)
        AutomationProperties.SetName(this, note is null ? words : words + " " + note);
        if (lead is not null)
        {
            lead.VerticalAlignment = VerticalAlignment.Center;
            lead.Margin = new Thickness(0, 0, PickerSpace.CellGap, 0);
            Put(lead, GridLength.Auto);
        }
        name = Theme.T(words, PickerSpace.Words, Theme.P.Text);
        name.VerticalAlignment = VerticalAlignment.Center;
        shared = note is not null;
        Put(name, shared ? GridLength.Auto : new GridLength(1, GridUnitType.Star));
        if (note is not null)
        {
            var faint = PickerSpace.Note(note);
            faint.Margin = new Thickness(PickerSpace.CellGap, NoteDrop, 0, 0);
            Put(faint, new GridLength(1, GridUnitType.Star));
        }
        Child = cells;
        MouseEnter += (_, _) => Paint();
        MouseLeave += (_, _) => Paint();
        MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            run();
        };
    }

    /// Something at the row's end, after what is there already.
    public PickerRow End(FrameworkElement? part)
    {
        if (part is null) return this;
        part.VerticalAlignment = VerticalAlignment.Center;
        part.Margin = new Thickness(PickerSpace.CellGap, part is TextBlock and not InkGlyph ? NoteDrop : 0, 0, 0);
        Put(part, GridLength.Auto);
        return this;
    }

    public bool Chosen
    {
        get => chosen;
        set
        {
            if (chosen == value) return;
            chosen = value;
            ChoiceOutline = chosen;
            AutomationProperties.SetItemStatus(this, chosen ? Tr("선택됨", "Selected") : "");
            SelectedTone.Set(cells, chosen);
            Toned?.Invoke(chosen);
            Paint();
        }
    }

    protected override Size MeasureOverride(Size constraint)
    {
        if (shared && !double.IsInfinity(constraint.Width))
            name.MaxWidth = Math.Max(0, constraint.Width - Padding.Left - Padding.Right) * NameShare;
        return base.MeasureOverride(constraint);
    }

    private void Paint() => Background = chosen ? Theme.P.Selected : IsMouseOver ? Theme.P.Hover : Brushes.Transparent;

    private void Put(FrameworkElement part, GridLength width)
    {
        cells.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
        Grid.SetColumn(part, cells.ColumnDefinitions.Count - 1);
        cells.Children.Add(part);
    }
}
