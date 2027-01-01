using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Lab;

namespace Bloom.Ui;

/// The left column before a job has started: the four tools, the one the job is for on its plane, and under them what
/// the job's screen lists (the colours measured on the picture put in).
internal sealed class StudioTools : Grid
{
    private readonly ChoiceList list = new() { Margin = new Thickness(0, StudioColumn.Above, 0, 0) };
    private readonly Dictionary<LabKind, StudioRow> rows = new();
    private readonly ContentControl rest = new() { Focusable = false };
    private readonly FrameworkElement rule = StudioLook.GroupRule();

    public StudioTools(IStudioOwner owner)
    {
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        list.Children.Add(StudioLook.GroupHead(Tr("도구", "Tools")));
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            var row = Row(kind);
            row.Picked += () =>
            {
                if (!row.On) owner.NewJob(kind);
            };
            rows[kind] = row;
            list.Children.Add(row);
        }
        list.Children.Add(rule);
        Children.Add(list);
        SetRow(rest, 1);
        Children.Add(rest);
    }

    /// A tool's line: its glyph and name, `tail` at the end.
    public static StudioRow Row(LabKind kind, FrameworkElement? tail = null) =>
        new(Theme.Glyph(LabKindText.Glyph(kind), 15, Theme.P.TextDim), LabKindText.Name(kind), tail) { ToolTip = Core.Hangul.KeepAll(LabKindText.About(kind)) };

    /// The column with `kind` chosen and `list` under the tools.
    public FrameworkElement With(LabKind kind, FrameworkElement? list)
    {
        foreach (var (k, row) in rows) row.On = k == kind;
        this.list.Choose(rows[kind], kind);
        if (!ReferenceEquals(rest.Content, list)) rest.Content = list;
        rule.Visibility = list is null ? Visibility.Collapsed : Visibility.Visible;
        return this;
    }

    /// `list` is wanted elsewhere: the start is over.
    public void Release() => rest.Content = null;
}
