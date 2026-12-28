using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Space;

/// The disk map and its largest files share the same scan and selection. Only an explicit choice
/// after the question moves anything to the Recycle Bin.
internal sealed partial class SpaceWindow : Window
{
    private readonly PopupMenu menu = new();
    private readonly DispatcherTimer tick = new() { Interval = TimeSpan.FromMilliseconds(450) };
    private SpaceScanner? scan;
    private SpaceDir? current;
    private DateTime bigAt = DateTime.MinValue;
    private int bigRun; // an older walk's late result is dropped

    public SpaceWindow(string? path) : this()
    {
        Scan(path ?? Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\");
    }

    private SpaceWindow()
    {
        Title = "Bloom Space Cleaner";
        Width = 1180;
        Height = 760;
        MinWidth = 720;
        MinHeight = 460;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        GlassFrame.Prepare(this);
        Shots.TrackIcon(this);
        Layout();

        map.Hovered += Hover;
        map.Opened += node => Show(node);
        map.Menu += (n, _) => OpenMenu(n);
        map.KindsChanged += Legend;
        map.PreviewMouseLeftButtonDown += (_, _) =>
        {
            if (map.Selected is not null && current is not null) Select(current, null);
        };
        tick.Tick += (_, _) => Tick();
        PreviewKeyDown += OnKey;
        MouseUp += (_, e) =>
        {
            if (e.ChangedButton == MouseButton.XButton1) Up();
        };
        Closed += (_, _) =>
        {
            ++bigRun;
            menu.Close();
            tick.Stop();
            scan?.Stop();
            Core.MemoryTrim.AfterBigWork("Space");
        };
    }

    public void Scan(string path)
    {
        if (!Directory.Exists(path))
        {
            if (scan is null) Drives();
            Tell(Tr("폴더를 찾을 수 없습니다.", "The folder was not found."));
            return;
        }
        scan?.Stop();
        scan = new SpaceScanner(path);
        scan.Start();
        tick.Start();
        Show(scan.Root);
        Drives();
    }

    private void Rescan()
    {
        if (current is not null) Scan(current.Path);
    }

    private void Show(SpaceDir node, SpaceNode? selected = null)
    {
        // Rows from the previous folder must no longer offer actions while the next walk runs.
        restoreListFocus = bigList.IsKeyboardFocusWithin;
        bigList.Children.Clear();
        if (node != current) bigScroll.ScrollToTop();
        current = node;
        bigAt = DateTime.MinValue;
        Crumbs();
        Select(node, selected);
        Tick();
    }

    private void Select(SpaceDir node, SpaceNode? selected)
    {
        map.Show(node, selected);
        foreach (SpaceRow row in bigList.Children) row.Selected = row.Tag == selected;
    }

    /// Above the folder where the scan began, start a new scan of its parent.
    private void Up()
    {
        if (current?.Parent is { } p) Show(p);
        else if (current is not null && new DirectoryInfo(current.Path).Parent is { } parent) Scan(parent.FullName);
    }

    private void GoTo(string path)
    {
        for (var n = current; n is not null; n = n.Parent)
            if (string.Equals(n.Path.TrimEnd('\\'), path.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
            {
                Show(n);
                return;
            }
        Scan(path);
    }

    private void Tick()
    {
        if (scan is null || current is null) return;
        bool running = scan.Running;
        double secs = ((scan.Finished ?? DateTime.UtcNow) - scan.Started).TotalSeconds;
        string status = running ? Tr("읽는 중", "Scanning") : Tr("읽기 완료", "Scan complete");
        string size = TreemapView.Size(Volatile.Read(ref scan.Root.Size));
        scanStatus = Tr($"{status}, {size}, 폴더 {scan.Folders:#,0}개, {secs:0.0}초", $"{status}, {size}, {scan.Folders:#,0} folders, {secs:0.0}s");
        work.Working = running;
        int denied = Volatile.Read(ref scan.DeniedFolders);
        warning.Text = denied > 0 ? Tr($"읽지 못한 폴더 {denied:#,0}개", $"{denied:#,0} folders could not be read") : "";
        warning.Visibility = denied > 0 ? Visibility.Visible : Visibility.Collapsed;
        empty.Visibility = !running && !current.Denied && current.FileCount == 0 && current.ChildCount == 0 ? Visibility.Visible : Visibility.Collapsed;
        folderSize.Text = TreemapView.Size(Volatile.Read(ref current.Size));
        Hover(null);
        map.Redraw();
        if (!running || DateTime.UtcNow - bigAt > TimeSpan.FromSeconds(2)) Big();
        if (!running) tick.Stop();
    }

    private void Hover(SpaceNode? n)
    {
        if (current is null) return;
        string summary = Tr($"파일 {current.FileCount:#,0}개, {folderSize.Text}", $"{current.FileCount:#,0} files, {folderSize.Text}");
        hoverText.Text = n is not null
            ? $"{n.Path}, {TreemapView.Size(Volatile.Read(ref n.Size))}" + (n.IsDir ? Tr($", 파일 {n.FileCount:#,0}개", $", {n.FileCount:#,0} files") : "")
            : Scanning ? scanStatus : summary;
        hoverText.ToolTip = n is null ? scanStatus : hoverText.Text;
    }

    private void PickFolder()
    {
        var dlg = new Microsoft.Win32.OpenFolderDialog { Title = Tr("크기를 볼 폴더", "Select Folder to Analyze Size"), InitialDirectory = current?.Path };
        if (dlg.ShowDialog(this) == true) Scan(dlg.FolderName);
    }

    private void OpenMenu(SpaceNode n, FrameworkElement? under = null) =>
        menu.Open(Actions(n), under, $"{n.Name}, {TreemapView.Size(Volatile.Read(ref n.Size))}");

    private List<ActionItem> Actions(SpaceNode n)
    {
        var items = new List<ActionItem>();
        if (n is SpaceDir nd) items.Add(new() { Title = Tr("이 폴더로 들어가기", "Open This Folder"), Glyph = '\uE8A7', Run = () => Show(nd) });
        items.Add(new() { Title = n.IsDir ? Tr("폴더 열기", "Open Folder") : Tr("열기", "Open"), Glyph = G.NewWindow, Run = () => Launch.Open(n.Path) });
        items.Add(new() { Title = Tr("탐색기에서 보기", "Show in Explorer"), Glyph = G.Folder, Run = () => Launch.Reveal(n.Path) });
        items.Add(new() { Title = Tr("경로 복사", "Copy path"), Glyph = G.Copy, Run = () => Launch.Copy(n.Path) });
        if (Deletable(n.Path)) items.Add(new() { Title = Tr("휴지통으로 이동…", "Move to Recycle Bin…"), Glyph = G.Delete, Run = () => AskDelete(n) });
        return items;
    }

    /// Never a drive root, Windows' own folders, or a profile / AppData folder itself.
    private static bool Deletable(string path)
    {
        string p = path.TrimEnd('\\');
        if (p.Length <= 3) return false;
        string[] keep =
        {
            Environment.GetFolderPath(Environment.SpecialFolder.Windows),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            Path.Combine(Path.GetPathRoot(p) ?? "", "Users"),
        };
        foreach (string k in keep)
            if (k.Length > 0 && string.Equals(p, k.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)) return false;
        // inside Windows or Program Files: never (apps and Windows break); inside the profile: the user's call
        foreach (string k in keep.Take(3))
            if (k.Length > 0 && p.StartsWith(k.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)) return false;
        return true;
    }

    private void AskDelete(SpaceNode n)
    {
        long size = Volatile.Read(ref n.Size);
        string what = n.IsDir ? Tr($"‘{n.Name}’ 폴더 (파일 {n.FileCount:#,0}개, {TreemapView.Size(size)})", $"Folder ‘{n.Name}’ ({n.FileCount:#,0} files, {TreemapView.Size(size)})") : $"‘{n.Name}’ ({TreemapView.Size(size)})";
        var answer = ConfirmWindow.Ask(this, Tr($"{what} 휴지통으로 이동", $"Move {what} to Recycle Bin"),
            Tr("휴지통에서 복원할 수 있습니다. 크기가 너무 커서 휴지통에 넣을 수 없으면 Windows 확인 창이 표시됩니다.", "You can restore it from the Recycle Bin. If it is too large for the Recycle Bin, Windows will show a confirmation dialog."),
            MessageBoxResult.Cancel,
            (Tr("휴지통으로 이동", "Move to Recycle Bin"), MessageBoxResult.Yes, ButtonTone.Accent),
            (Tr("취소", "Cancel"), MessageBoxResult.Cancel, ButtonTone.Plain));
        if (answer == MessageBoxResult.Yes) Delete(n);
    }

    private void Delete(SpaceNode n)
    {
        if (!Recycle(n.Path))
        {
            Tell(Tr("휴지통으로 옮기지 못했습니다. 파일을 쓰는 앱을 닫고 권한을 확인한 뒤 다시 시도하세요.", "Could not move to Recycle Bin. Close any app using the file, check permissions, and try again."), hold: true);
            return;
        }
        // the map forgets it at once; its totals are read now, not when asked (the scan may have added to a folder since),
        // and a folder is cut off so what the scan still counts under it no longer reaches the folders above
        var (size, files) = n is SpaceDir d ? d.Detach() : (Volatile.Read(ref n.Size), n.FileCount);
        n.Parent?.Remove(n);
        n.Parent?.Grow(-size, -files);
        Show(IsUnder(current, n) ? n.Parent ?? scan!.Root : current!);
        Tell(Tr($"휴지통으로 옮겼습니다, {TreemapView.Size(size)}", $"Moved to the Recycle Bin, {TreemapView.Size(size)}"));
        Drives();
    }

    private static bool IsUnder(SpaceNode? node, SpaceNode ancestor)
    {
        for (var x = node; x is not null; x = x.Parent)
            if (x == ancestor) return true;
        return false;
    }

    private bool Recycle(string path) => Bloom.Native.ShellFiles.Recycle(path, new WindowInteropHelper(this).Handle);

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (menu.IsOpen)
        {
            e.Handled = menu.HandleKey(e.Key);
            return;
        }
        switch (e.Key)
        {
            case Key.Back:
                Up();
                break;
            case Key.F5:
                Rescan();
                break;
            case Key.Escape:
                if (dismiss.Visibility == Visibility.Visible) Dismiss();
                else Close();
                break;
            default:
                return;
        }
        e.Handled = true;
    }

    public void Capture(string file) => Shots.Save(frame, file);

    public bool Scanning => scan?.Running == true;

    /// QA: into the largest folder shown, as a click would.
    public void EnterLargestForQa()
    {
        if (current?.Children().OfType<SpaceDir>().FirstOrDefault() is { } d) Show(d);
    }

    public string StatusForQa => warning.Text.Length == 0 ? scanStatus : $"{scanStatus}, {warning.Text}";

    public WeakReference? RootForQa => scan is null ? null : new WeakReference(scan.Root);
}
