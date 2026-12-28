using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Bloom.Search;

namespace Bloom.Ui;

/// Where the sections of a view go that are not one list from top to bottom (Section.Place): columns side by side, each
/// holding one or more sections under their headers, and grids of cards. The places are made as the sections are drawn,
/// in their order, which stays the keyboard's.
internal sealed class ViewBoard(double least = 220, double above = 0)
{
    private readonly SideColumns columns = new() { Least = least, Above = above };
    private readonly List<StackPanel> made = [];

    /// The section in `column` (0 at the left) under its header; `gap`: more room over the header, `into`: the panel its
    /// rows go into under it instead of one under another in the column.
    public Func<Panel, Panel> In(int column, string title, string? note = null, double share = 1, double gap = 0, Func<Panel>? into = null) => list =>
    {
        if (columns.Parent is null)
        {
            // drawn anew with the same sections (another theme): what the columns still hold is no row of the list any more
            columns.Children.Clear();
            made.Clear();
            list.Children.Add(columns);
        }
        while (made.Count <= column)
        {
            var next = new StackPanel();
            made.Add(next);
            columns.Children.Add(next);
        }
        SideColumns.SetShare(made[column], share);
        return Under(title, note, gap, into)(made[column]);
    };

    /// A section under its header with `gap` more room over it, in the list itself.
    public static Func<Panel, Panel> Under(string title, string? note = null, double gap = 0, Func<Panel>? into = null) => list =>
    {
        var head = Section2.Header(title, note);
        head.Margin = head.Margin with { Top = head.Margin.Top + gap };
        list.Children.Add(head);
        if (into is null) return list;
        var panel = into();
        list.Children.Add(panel.Parent as FrameworkElement ?? panel);
        return panel;
    };

    /// Cards in `across` equal columns, `gap` apart: each card keeps half of it round itself (CardRow.Margins).
    public static Func<Panel> Cards(int across, double gap) => () => new UniformGrid { Columns = across, Margin = Round(gap) };

    private static Thickness Round(double gap) => new(LauncherSpace.Side - gap / 2, -gap / 2, LauncherSpace.Side - gap / 2, -gap / 2);
}
