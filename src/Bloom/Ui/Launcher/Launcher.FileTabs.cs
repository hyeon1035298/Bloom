using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.App;
using Bloom.Search;

namespace Bloom.Ui;

/// The file view's kinds at the search line's right: the common ones side by side, and behind the last place the others
/// (유니티, 어도비, 압축 …), which stands lit with its name while one of them is chosen. Ctrl+Tab goes through them all.
internal sealed partial class Launcher
{
    /// How many of Engine.FileKinds stand in the search line, fewer in a narrow one; the rest are behind them.
    private const int FileTabsShown = 5;

    /// What stays for the words typed beside them.
    private const double KindsBoxLeast = 160;

    private int kindsShown;

    /// File search: only this kind (Engine.FileKinds).
    public void SetFileKind(string key)
    {
        fileKind = Engine.FileKind(key).key;
        if (Mode == Mode.Files) Refresh(false);
        UpdateChrome();
    }

    private void StepFileKind(int d)
    {
        var keys = Engine.FileKinds.Select(k => k.key).ToList();
        SetFileKind(keys[(keys.IndexOf(fileKind) + d + keys.Count) % keys.Count]);
    }

    private void PickFileKind(FrameworkElement near)
    {
        var list = Engine.FileKinds.Select(k => new ActionItem
        {
            Title = k.name,
            Glyph = k.glyph,
            On = k.key == fileKind,
            StayOpen = true,
            Run = () => SetFileKind(k.key),
        }).ToList();
        Choose(Tr("파일 종류", "File Type"), list, near, select: Array.FindIndex(Engine.FileKinds, k => k.key == fileKind));
    }

    /// As many of the kinds side by side as leave room to type in.
    private FrameworkElement FileTabs()
    {
        kindsShown = FileTabsShown;
        var line = FileTabs(kindsShown);
        while (kindsShown > 0 && !KindsFit(line)) line = FileTabs(--kindsShown);
        return line;
    }

    private FrameworkElement FileTabs(int count)
    {
        var shown = Engine.FileKinds.Take(count).ToList();
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (count > 0)
        {
            var tabs = new Segmented(shown.Select(k => (k.key, k.name)), fileKind, form: SegmentedForm.Bar) { ToolTip = Tr("Ctrl+Tab으로 전환", "Ctrl+Tab to switch") };
            tabs.Picked += key => Dispatcher.BeginInvoke(new Action(() => SetFileKind(key))); // after the click: the chrome is rebuilt
            line.Children.Add(tabs);
        }
        line.Children.Add(OtherKinds(shown.Exists(k => k.key == fileKind) ? null : Engine.FileKind(fileKind).name, PickFileKind));
        return line;
    }

    private bool KindsFit(FrameworkElement line)
    {
        line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return LineRoom() - line.DesiredSize.Width >= KindsBoxLeast;
    }

    /// The kinds chosen anew for the room there is now, where that has too many of them or may have room for more.
    private void FitFileTabs()
    {
        if (hint.Children is not [FrameworkElement line] || (kindsShown == FileTabsShown && KindsFit(line))) return;
        hint.Children.Clear();
        hint.Children.Add(FileTabs());
    }

    /// The last place among the kinds, which opens the whole list: an arrow, after `chosen`'s name when that is a kind
    /// with no place of its own.
    private static SmoothBorder OtherKinds(string? chosen, Action<FrameworkElement> open)
    {
        double height = LauncherSpace.ChipHeight, side = 9, gap = 2;
        var line = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
        if (chosen is not null) line.Children.Add(Theme.Label(chosen, 13, Theme.P.Text, inBorder: true));
        var arrow = Theme.Glyph(G.Down, 9, Theme.P.TextDim);
        arrow.Margin = new Thickness(chosen is null ? 0 : 7, 1, 0, 0);
        line.Children.Add(arrow);
        Brush rest = chosen is null ? Brushes.Transparent : Theme.P.Selected;
        var b = new SmoothBorder
        {
            Height = height,
            Role = () => Radii.Control(height),
            Padding = new Thickness(side, 0, side, 0),
            Margin = new Thickness(gap, 0, 0, 0),
            Background = rest,
            Cursor = Cursors.Hand,
            VerticalAlignment = VerticalAlignment.Center,
            ToolTip = Tr("다른 종류 고르기", "Choose another type"),
            Child = line,
        };
        b.MouseEnter += (_, _) => b.Background = chosen is null ? Theme.P.Hover : rest;
        b.MouseLeave += (_, _) => b.Background = rest;
        b.MouseLeftButtonUp += (_, e) =>
        {
            open(b);
            e.Handled = true;
        };
        return b;
    }
}
