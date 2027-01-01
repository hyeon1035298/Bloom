using System;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Space;

internal sealed partial class SpaceWindow
{
    private readonly TextBlock bigTitle = Theme.T("", TextSize.Aside, Theme.P.TextFaint);
    private readonly StackPanel bigList = new();
    private bool restoreListFocus;
    private readonly ScrollViewer bigScroll = new()
    {
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
        Template = Launcher.ThinScroll(),
        Focusable = false,
    };

    private void Drives()
    {
        object? focused = drives.Children.OfType<SpaceRow>().FirstOrDefault(row => row.IsKeyboardFocused)?.Tag;
        drives.Children.Clear();
        foreach (var drive in SpaceScanner.Drives())
        {
            try
            {
                AddDrive(drive.Name, drive.VolumeLabel, drive.TotalSize, drive.AvailableFreeSpace);
            }
            catch (IOException) { } // a removable drive left since the ready check
            catch (UnauthorizedAccessException) { }
        }
        if (focused is not null) drives.Children.OfType<SpaceRow>().FirstOrDefault(row => focused.Equals(row.Tag))?.Focus();
    }

    private void AddDrive(string path, string label, long total, long free)
    {
        double used = total > 0 ? 1 - (double)free / total : 0;
        var line = Line();
        line.Margin = new Thickness(16, 0, 16, 0);
        line.Children.Add(Theme.T(path.TrimEnd('\\'), TextSize.Row, Theme.P.Text, Theme.Medium, false));
        line.Children.Add(new GaugeBar(10) { Width = 72, Share = used, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 12, 0) });
        string amount = TreemapView.Size(free);
        string left = Tr($"{amount} 남음", $"{amount} free");
        line.Children.Add(Theme.T(left, TextSize.Aside, GaugeLimits.OfDisk(100 * used).Ink() ?? Theme.P.TextFaint, ellipsis: false));
        string name = string.IsNullOrEmpty(label) ? path : $"{path} {label}";
        string capacity = TreemapView.Size(total);
        string details = Tr($"남은 공간 {amount} / {capacity} ({1 - used:0%})", $"Free {amount} / {capacity} ({1 - used:0%})");
        drives.Children.Add(new SpaceRow($"{name}, {left}", line, () => Scan(path))
        {
            Tag = path,
            Selected = string.Equals(Path.GetPathRoot(scan?.Root.Path), path, StringComparison.OrdinalIgnoreCase),
            ToolTip = name + Environment.NewLine + details,
            Margin = new Thickness(0, 0, 12, 0),
        });
    }

    private DockPanel Files()
    {
        var files = new DockPanel();
        var header = new DockPanel { Height = 44, Margin = new Thickness(20, 0, 20, 0) };
        header.Children.Add(Theme.T(Tr("큰 파일", "Large files"), 14, Theme.P.Text, Theme.Semi, false));
        bigTitle.Margin = new Thickness(12, 0, 0, 0);
        header.Children.Add(bigTitle);
        files.Children.Add(Above(header));
        bigScroll.Content = bigList;
        files.Children.Add(bigScroll);
        return files;
    }

    // The walk can cover hundreds of thousands of entries and runs every two seconds during a scan.
    // Only the rows are made on the UI thread. Keep the keyboard on the same file through a refresh.
    private async void Big()
    {
        if (current is not { } at) return;
        bigAt = DateTime.UtcNow;
        int run = ++bigRun;
        var top = await System.Threading.Tasks.Task.Run(() => at.Largest(40, 400_000));
        if (run != bigRun || current != at) return;
        var focus = bigList.Children.OfType<SpaceRow>().FirstOrDefault(row => row.IsKeyboardFocused);
        var keep = focus?.Tag ?? map.Selected;
        bigList.Children.Clear();
        foreach (var f in top) bigList.Children.Add(BigRow(f));
        var kept = bigList.Children.OfType<SpaceRow>().FirstOrDefault(row => row.Tag == keep);
        if (focus is not null || restoreListFocus && !IsKeyboardFocusWithin) (kept ?? bigList.Children.OfType<SpaceRow>().FirstOrDefault())?.Focus();
        restoreListFocus = false;
        if (kept is { Selected: true }) kept.BringIntoView();
    }

    private static SmoothBorder Dot(SpaceKind kind) => new()
    {
        Width = 10,
        Height = 10,
        CornerRadius = new CornerRadius(3),
        Background = kind.Tint(.7),
        VerticalAlignment = VerticalAlignment.Center,
    };

    private SpaceRow BigRow(SpaceNode f)
    {
        var line = new DockPanel { Margin = new Thickness(12, 0, 12, 0) };
        line.Children.Add(Dot(SpaceKind.Of(f.Name)));
        var size = Theme.T(TreemapView.Size(f.Size), TextSize.Row, Theme.P.Text, ellipsis: false);
        Typography.SetNumeralAlignment(size, FontNumeralAlignment.Tabular);
        DockPanel.SetDock(size, Dock.Right);
        line.Children.Add(size);
        var text = new StackPanel { Margin = new Thickness(12, 0, 12, 0), VerticalAlignment = VerticalAlignment.Center };
        var name = Theme.T(f.Name, TextSize.Row, Theme.P.Text);
        name.Height = 20;
        text.Children.Add(name);
        string folder = f.Parent == current ? bigTitle.Text : f.Parent?.Name ?? "";
        var where = Theme.T(folder, TextSize.Aside, Theme.P.TextFaint);
        where.Height = 18;
        text.Children.Add(where);
        line.Children.Add(text);
        void Choose()
        {
            if (f.Parent is not { } parent) return;
            if (parent == current) Select(parent, f);
            else Show(parent, f);
        }
        double inset = StyleForm.Now.Bands.Card ? 8 : 12;
        var row = new SpaceRow($"{f.Name}, {folder}, {size.Text}", line, Choose)
        {
            Tag = f,
            Margin = new Thickness(inset, 0, inset, 2),
            Selected = f == map.Selected,
            ToolTip = f.Path,
        };
        row.MouseRightButtonUp += (_, _) => OpenMenu(f);
        row.KeyDown += (_, e) =>
        {
            if (e.Key == Key.Apps || e.Key == Key.F10 && Keyboard.Modifiers == ModifierKeys.Shift) OpenMenu(f, row);
            else if (e.Key is Key.Up or Key.Down)
            {
                int index = bigList.Children.IndexOf(row) + (e.Key == Key.Up ? -1 : 1);
                if (index >= 0 && index < bigList.Children.Count) bigList.Children[index].Focus();
            }
            else return;
            e.Handled = true;
        };
        return row;
    }
}
