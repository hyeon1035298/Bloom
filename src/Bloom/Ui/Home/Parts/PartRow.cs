using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Search;

namespace Bloom.Ui;

/// A part (IHomePart) as a row of its home block, chosen by ↑ ↓ like any row. What Enter does follows how the part stands,
/// and so does the footer that says it, without the block being drawn anew under the hand that uses it.
internal static class PartRow
{
    /// The corners of what lies on `ground`.
    public static CornerRadius Corner(PartGround ground) => ground switch
    {
        PartGround.Tile => Radii.Tile,
        PartGround.Line => Radii.Row,
        _ => Radii.Card,
    };

    /// The line round a tile the keys are on: it has a fill of its own among others that are on or off, so that a step of
    /// that alone would not be found.
    private const double TileLine = 1;

    /// The part that `row` shows; null: it is no row of one.
    public static IHomePart? Shown(Row row) => ((row.Child as HomeCardBox)?.Child ?? row.Child) as IHomePart;

    /// `label`: what Enter does now; `relabelled` is told when that changes. `pick` chooses the row by its id, as a press on
    /// what the part has to set does. `block`: the key of the home block it is where it is drawn in that of another
    /// (HomeJoin), by which 홈 편집 finds it there.
    public static Row Make(ResultItem item, FrameworkElement view, PartGround ground, Func<string> label, Action<ResultItem> relabelled, Action<string> pick, string? block = null)
    {
        var part = (IHomePart)view;
        var row = new Row(item, double.NaN) { CornerRadius = Corner(ground), Margin = default, Padding = default, Child = block is null ? view : new HomeCardBox { Tag = block, Child = view } };
        bool chosen = false, tile = ground == PartGround.Tile && part.Pressed;
        if (tile) (row.BorderThickness, view.Margin) = (new Thickness(TileLine), new Thickness(-TileLine)); // the part goes to the tile's edge

        void Tell()
        {
            if (part.Digit is { } digit) (row.CapPlace, row.CapOver) = (digit.Place, digit.Over);
            if (part.Pressed) AutomationProperties.SetName(row, part.Said); // a button to a screen reader
        }
        void Label()
        {
            if (row.Item is not { } shown || shown.PrimaryLabel == label()) return;
            shown.PrimaryLabel = label();
            relabelled(shown);
        }

        Tell();
        if (part.Pressed)
        {
            row.Cursor = Cursors.Hand;
            ButtonPress.On(row);
        }
        else view.PreviewMouseLeftButtonDown += (_, _) => pick(item.Id);
        row.OwnLook = selected =>
        {
            var p = Theme.P;
            bool over = part.Pressed && row.IsMouseOver;
            // what is on stays lit while it is chosen, or it would look turned off
            row.Background = part.Lit ? selected || over ? p.TileOnHover : p.TileOn
                : selected ? p.Selected
                : tile ? over ? p.BtnHover : p.Raised
                : over ? p.Hover : Brushes.Transparent;
            if (tile) row.BorderBrush = selected ? p.EdgeStrong : null;
            if (selected) Label();
            if (selected == chosen) return;
            chosen = selected;
            SelectedTone.Set(view, selected);
        };
        row.OwnLook(false);
        row.Tick = () =>
        {
            row.Item?.Run = item.Run; // a kept row gets the item of a later opening (Row.Reuse), which knows nothing of its view
            if (chosen) Label();
        };
        part.Updated += () =>
        {
            Tell();
            row.OwnLook(chosen);
            if (chosen) SelectedTone.Again(view); // what was drawn anew is lit for the plane too
        };
        return row;
    }
}
