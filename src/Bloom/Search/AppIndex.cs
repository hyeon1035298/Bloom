using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using Bloom.Core;
using Bloom.Native;

namespace Bloom.Search;

internal sealed class AppEntry
{
    public string Id = "";
    public string Name = ""; // what Bloom shows (the user's name for it, if they gave one)
    public string Original = ""; // the shortcut's / app's own name
    public List<string>? BaseAliases;
    public string Path = ""; // shortcut file, or shell:AppsFolder\<AUMID>
    public string Source = ""; // lnk | url | uwp
    public string? Folder; // Start Menu sub-folder, shown as the subtitle
    public string? Target; // resolved .lnk target (exe), for "파일 위치 열기"
    public string? Arguments; // what the shortcut starts it with
    public string? AppId; // its AppUserModelID: a Store app's own, or the one its shortcut carries (AppWindows)
    public string? Was; // the id its shortcut would give it, where it is listed by the name Windows shows (AppIndex.ShownAs)
    public MatchTarget Match = null!;
}

/// Start Menu and Desktop shortcuts plus AppsFolder apps (Store / packaged apps
/// such as Claude, 메모장, Windows 녹음기 that have no .lnk). Rescanned when the folders change.
internal sealed class AppIndex : IDisposable
{
    private volatile List<AppEntry> apps = new();
    private readonly List<FileSystemWatcher> watchers = new();
    private readonly Timer debounce;
    private readonly RescanRequests scans = new();
    private volatile bool disposed;

    public event Action? Changed;

    public IReadOnlyList<AppEntry> Apps => apps;

    public bool Ready { get; private set; }

    private volatile Func<AppEntry, bool>? keep;

    /// QA pictures and the recording mode: only these apps are searched, now and after every rescan (the PC's own
    /// stay out of promo frames).
    public void KeepForQa(Func<AppEntry, bool> only)
    {
        keep = only;
        apps = apps.Where(only).ToList();
    }

    private static readonly string[] StartMenus =
    {
        System.IO.Path.Combine(Paths.AppData, @"Microsoft\Windows\Start Menu\Programs"),
        System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs"),
    };

    private static readonly string[] Desktops =
    {
        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
        Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory),
    };

    public AppIndex()
    {
        debounce = new Timer(_ => Rescan(), null, Timeout.Infinite, Timeout.Infinite);
    }

    public void Start()
    {
        Rescan();
        foreach (string dir in StartMenus) Watch(dir, true);
        foreach (string dir in Desktops) Watch(dir, false);
    }

    private void Watch(string dir, bool sub)
    {
        if (!Directory.Exists(dir)) return;
        try
        {
            var w = new FileSystemWatcher(dir) { IncludeSubdirectories = sub, NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite };
            FileSystemEventHandler h = (_, e) =>
            {
                if (Matters(e.ChangeType, e.Name, e.FullPath, sub)) debounce.Change(2500, Timeout.Infinite);
            };
            w.Created += h;
            w.Deleted += h;
            w.Changed += h;
            w.Renamed += (_, e) =>
            {
                if (IsShortcut(e.OldName) || Matters(e.ChangeType, e.Name, e.FullPath, sub)) debounce.Change(2500, Timeout.Infinite);
            };
            w.EnableRaisingEvents = true;
            watchers.Add(w);
        }
        catch (Exception e)
        {
            Log.Error("watch " + dir, e);
        }
    }

    /// An event that can change the list: a shortcut, and in a Start menu (`sub`) a folder, whose shortcuts come and go
    /// with it. A download, a document saved or a file edited on the desktop is none of those, and starts no scan.
    internal static bool Matters(WatcherChangeTypes change, string? name, string fullPath, bool sub)
    {
        if (IsShortcut(name)) return true;
        if (!sub) return false;
        return change switch
        {
            WatcherChangeTypes.Deleted => true, // a folder or a file: no longer there to tell
            WatcherChangeTypes.Created or WatcherChangeTypes.Renamed => Directory.Exists(fullPath),
            _ => false, // a folder's own write time moves with the files in it, which come as their own events
        };
    }

    /// What the list is made of: .lnk, .url and .appref-ms files.
    internal static bool IsShortcut(string? name) =>
        System.IO.Path.GetExtension(name) is { } ext && (ext.Equals(".lnk", StringComparison.OrdinalIgnoreCase) ||
            ext.Equals(".url", StringComparison.OrdinalIgnoreCase) || ext.Equals(".appref-ms", StringComparison.OrdinalIgnoreCase));

    /// Re-reads everything on a background STA thread (the shell objects want one).
    public void Rescan()
    {
        if (disposed || !scans.Request()) return;
        var t = new Thread(() =>
        {
            do
            {
                try
                {
                    ScanOnce(Scan);
                }
                catch (Exception e)
                {
                    Log.Error("app scan", e);
                }
            }
            while (!disposed && scans.NextPass());
        })
        { IsBackground = true, Name = "app-scan" };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }

    internal void ScanOnce(Func<List<AppEntry>> scan)
    {
        var started = DateTime.UtcNow;
        var list = scan();
        if (keep is { } only) list = list.Where(only).ToList();
        // Dispose closes publication, not the STA's shell call, which can take much longer.
        lock (scans)
        {
            if (disposed) return;
            apps = list;
            Ready = true;
            Changed?.Invoke();
        }
        Log.Write($"apps: {list.Count} in {(DateTime.UtcNow - started).TotalMilliseconds:0} ms");
    }

    /// The shortcut of an uninstaller, by its name. A program whose own name ends that way ("Display Driver Uninstaller") is
    /// one to list, unless what it starts is an uninstaller's file (Removes).
    internal static bool Skip(string name)
    {
        string n = name.ToLowerInvariant();
        return n.Contains("uninst") && (n.StartsWith("uninst", StringComparison.Ordinal) || !n.EndsWith(" uninstaller", StringComparison.Ordinal))
            || n.Contains("언인스톨") || n.EndsWith(" 제거", StringComparison.Ordinal) || n.StartsWith("제거 ", StringComparison.Ordinal);
    }

    /// The file of an uninstaller ("unins000.exe", "Uninstall.exe"); not the program that is itself called `name`.
    internal static bool Removes(string? file, string name) =>
        System.IO.Path.GetFileNameWithoutExtension(file) is { } f && !f.Equals(name, StringComparison.OrdinalIgnoreCase)
            && (f.StartsWith("unins", StringComparison.OrdinalIgnoreCase) || f.Contains("uninst", StringComparison.OrdinalIgnoreCase));

    private static List<AppEntry> Scan()
    {
        var byName = new Dictionary<string, AppEntry>(StringComparer.OrdinalIgnoreCase);
        using var resolver = new LinkResolver();
        foreach (string root in StartMenus)
        {
            if (!Directory.Exists(root)) continue;
            foreach (string file in SafeFiles(root, true)) AddFile(byName, resolver, file, root);
        }
        var menu = byName.Values.Where(a => a.Source == "lnk").ToList(); // the app folder has these beside the Store apps
        foreach (string root in Desktops)
        {
            if (!Directory.Exists(root)) continue;
            foreach (string file in SafeFiles(root, false)) AddFile(byName, resolver, file, null);
        }
        AppsFolder(byName, menu);
        return Named(byName.Values);
    }

    /// Which of the Start menu's shortcuts the app folder's `aumid` is, where Windows shows it by another name than its
    /// file has: the one that carries that id, else the one that starts the same program in the same way. Null: none, or
    /// more than one.
    internal static AppEntry? ShortcutOf(IReadOnlyList<AppEntry> menu, string aumid, string? target, string? arguments)
    {
        static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        AppEntry? Only(Func<AppEntry, bool> fits) => menu.Where(fits).Take(2).ToList() is [var one] ? one : null;
        return Only(a => Same(a.AppId, aumid)) ?? (target is null ? null : Only(a => a.AppId is null && Same(a.Target, target) && Same(a.Arguments, arguments)));
    }

    /// `shortcut` by the name Windows shows and under the id the app folder has. The files of Windows' own tools are named
    /// in English whatever its language is: that name still finds them. So are the folders they lie in, which are left out.
    private static AppEntry ShownAs(AppEntry shortcut, string name, string aumid) => new()
    {
        Id = "uwp:" + aumid,
        Was = shortcut.Id,
        Name = name,
        Path = shortcut.Path,
        Source = shortcut.Source,
        Target = shortcut.Target,
        Arguments = shortcut.Arguments,
        AppId = shortcut.AppId,
        BaseAliases = [.. Aliases(name, null) ?? [], shortcut.Name, .. shortcut.BaseAliases ?? []],
    };

    /// What the user has under the id a shortcut gave an app (AppEntry.Was: a favorite, how often it was opened, what it was
    /// picked for, its keys) goes on under the one it is listed by. On the UI thread. Whether keys were among it, which are
    /// then to be registered again.
    public bool MoveKept()
    {
        var moved = apps.Where(a => a.Was is not null).ToDictionary(a => a.Was!, a => a.Id);
        if (moved.Count == 0) return false;
        Favorites.Rekey(moved);
        Usage.Rekey(moved);
        QueryMemory.Rekey(moved);
        return ItemKeys.Rekey(moved);
    }

    /// The user's Bloom-only names on top (the original name stays searchable), sorted by what is shown.
    private static List<AppEntry> Named(IEnumerable<AppEntry> entries)
    {
        var list = new List<AppEntry>();
        foreach (var a in entries)
        {
            if (a.Original.Length == 0) a.Original = a.Name;
            string? custom = AppNames.Get(a.Id);
            a.Name = custom ?? a.Original;
            var aliases = a.BaseAliases is null ? new List<string>() : new List<string>(a.BaseAliases);
            if (custom is not null) aliases.Add(a.Original);
            a.Match = new MatchTarget(a.Name, aliases.Count == 0 ? null : aliases);
            list.Add(a);
        }
        list.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return list;
    }

    /// After a rename: the names and order again without a rescan.
    public void ApplyNames()
    {
        apps = Named(apps);
        Changed?.Invoke();
    }

    private static IEnumerable<string> SafeFiles(string root, bool recurse)
    {
        var opts = new EnumerationOptions { RecurseSubdirectories = recurse, IgnoreInaccessible = true, AttributesToSkip = FileAttributes.System };
        string[] files;
        try
        {
            files = Directory.GetFiles(root, "*", opts);
        }
        catch
        {
            yield break;
        }
        foreach (string f in files)
            if (IsShortcut(f)) yield return f;
    }

    private static void AddFile(Dictionary<string, AppEntry> byName, LinkResolver resolver, string file, string? root)
    {
        string name = System.IO.Path.GetFileNameWithoutExtension(file);
        if (Skip(name) || byName.ContainsKey(name)) return;
        string ext = System.IO.Path.GetExtension(file).ToLowerInvariant();
        var (target, arguments, appId) = ext == ".lnk" ? resolver.Read(file) : default;
        if (Removes(target, name)) return;
        string? folder = null;
        if (root is not null)
        {
            string? dir = System.IO.Path.GetDirectoryName(file);
            if (dir is not null && dir.Length > root.Length) folder = dir[(root.Length + 1)..];
        }
        byName[name] = new AppEntry
        {
            Id = "app:" + file.ToLowerInvariant(),
            Name = name,
            Path = file,
            Source = ext == ".url" ? "url" : "lnk",
            Folder = folder,
            Target = target,
            Arguments = arguments,
            AppId = appId,
            BaseAliases = Aliases(name, target),
        };
    }

    /// The target exe's own name ("msedge", "Code") and a few English names users type.
    private static List<string>? Aliases(string name, string? target)
    {
        List<string>? list = null;
        if (target is not null)
        {
            string exe = System.IO.Path.GetFileNameWithoutExtension(target);
            if (!string.Equals(exe, name, StringComparison.OrdinalIgnoreCase) && exe.Length >= 2) (list ??= new()).Add(exe);
        }
        string? extra = name switch
        {
            "메모장" => "notepad",
            "계산기" => "calculator",
            "그림판" => "paint mspaint",
            "캡처 도구" => "snipping tool",
            "Windows 녹음기" => "sound recorder voice",
            "설정" => "settings",
            "파일 탐색기" => "explorer",
            "명령 프롬프트" => "cmd command prompt",
            "작업 관리자" => "task manager taskmgr",
            "제어판" => "control panel",
            "사진" => "photos",
            "카메라" => "camera",
            "시계" => "clock alarm",
            "터미널" => "terminal wt",
            "Windows 터미널" => "terminal wt",
            _ => null,
        };
        if (extra is not null) (list ??= new()).Add(extra);
        return list;
    }

    /// What a shortcut starts, as the app folder tells it: System.Link.TargetParsingPath and System.Link.Arguments.
    private static readonly PropertyKey LinkTarget = new("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25", 2), LinkArguments = new("436F2667-14E2-4FEB-B30A-146C53B5B674", 100);

    /// Every app Windows knows, by the name it shows; what it starts, for those that are a shortcut (a Store app's id has
    /// a "!").
    private static void AppsFolder(Dictionary<string, AppEntry> byName, List<AppEntry> menu)
    {
        IntPtr pFolder = IntPtr.Zero, pEnum = IntPtr.Zero;
        IShellItem? folder = null;
        IEnumShellItems? e = null;
        try
        {
            if (ShellCom.SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ShellCom.IID_IShellItem, out pFolder) != 0 || pFolder == IntPtr.Zero) return;
            folder = (IShellItem)Marshal.GetObjectForIUnknown(pFolder);
            folder.BindToHandler(IntPtr.Zero, ShellCom.BHID_EnumItems, ShellCom.IID_IEnumShellItems, out pEnum);
            if (pEnum == IntPtr.Zero) return;
            e = (IEnumShellItems)Marshal.GetObjectForIUnknown(pEnum);
            while (e.Next(1, out IShellItem? item, out uint got) == 0 && got == 1 && item is not null)
            {
                try { Add(item); }
                finally { Marshal.ReleaseComObject(item); }
            }
        }
        catch (Exception ex)
        {
            Log.Error("appsfolder", ex);
        }
        finally
        {
            if (e is not null) Marshal.ReleaseComObject(e);
            if (folder is not null) Marshal.ReleaseComObject(folder);
            if (pEnum != IntPtr.Zero) Marshal.Release(pEnum);
            if (pFolder != IntPtr.Zero) Marshal.Release(pFolder);
        }

        void Add(IShellItem item)
        {
            // Most names are already listed. Avoid opening a property store for them. Test
            // the current dictionary: a preceding item may have just renamed a shortcut.
            string? name = ShellCom.Name(item, ShellCom.SIGDN_NORMALDISPLAY);
            if (string.IsNullOrEmpty(name) || Skip(name) || byName.ContainsKey(name)) return;
            string? id = ShellCom.Name(item, ShellCom.SIGDN_PARENTRELATIVEPARSING);
            if (string.IsNullOrEmpty(id) || id.StartsWith("http", StringComparison.OrdinalIgnoreCase)) return;
            var (target, arguments) = id.Contains('!') ? default : LinkOf(item);
            if (Removes(target ?? id, name)) return;
            if (ShortcutOf(menu, id, target, arguments) is { } shortcut)
            {
                menu.Remove(shortcut);
                byName.Remove(shortcut.Name);
                byName[name] = ShownAs(shortcut, name, id);
                return;
            }
            byName[name] = new AppEntry
            {
                Id = "uwp:" + id,
                Name = name,
                Path = @"shell:AppsFolder\" + id,
                Source = "uwp",
                AppId = id,
                BaseAliases = Aliases(name, null),
            };
        }
    }

    private static (string? Target, string? Arguments) LinkOf(IShellItem item)
    {
        if (PropertyStore.OfItem(item) is not { } store) return default;
        string target = PropertyStore.Text(store, LinkTarget), arguments = PropertyStore.Text(store, LinkArguments);
        Marshal.ReleaseComObject(store);
        return (target.Length > 0 ? target : null, arguments.Length > 0 ? arguments : null);
    }

    public void Dispose()
    {
        lock (scans) disposed = true;
        foreach (var w in watchers) w.Dispose();
        debounce.Dispose();
    }
}
