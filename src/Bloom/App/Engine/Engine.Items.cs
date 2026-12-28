using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Bloom.Ai;
using Bloom.Browser;
using Bloom.Core;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.App;

/// Turning what was found (apps, commands, files, links, ids) into result rows.
internal sealed partial class Engine
{
    // ── items ───────────────────────────────────────────────────────────────────────────────────
    public ResultItem FromApp(AppEntry a)
    {
        var item = new ResultItem
        {
            Id = a.Id,
            Kind = ItemKind.App,
            Title = a.Name,
            Subtitle = a.Folder,
            Accessory = a.Source == "uwp" ? Tr("앱", "App") : a.Source == "url" ? Tr("바로 가기", "Shortcut") : Tr("앱", "App"),
            Icon = IconSpec.Shell(a.Path),
            Data = a,
            DragPath = a.Source == "url" ? null : a.Path, // the taskbar holds programs, not web / Steam shortcuts
            AsFavorite = new Favorites.Entry { Id = a.Id, Kind = a.Source == "uwp" ? "uwp" : "app", Title = a.Name, Target = a.Path },
        };
        item.Run = () =>
        {
            Usage.Touch(a.Id);
            Launch.Open(a.Path);
        };
        // as administrator: shortcuts and programs; a Store app only through its command alias (pwsh.exe, wt.exe);
        // web / Steam shortcuts never
        string? elevate = a.Source switch { "uwp" => StoreAlias(a.Path), "url" => null, _ => a.Path };
        if (elevate is not null)
            item.Side = new ActionItem { Title = Tr("관리자 권한으로 실행", "Run as administrator"), SideLabel = Tr("관리자로 실행", "Run as admin"), Keys = "Ctrl+Shift+Enter", Glyph = G.Shield, Run = () => { Usage.Touch(a.Id); Launch.RunAsAdmin(elevate); } };
        item.Steps = () => AppSteps(a, item.Side);
        item.MoreActions = () =>
        {
            var list = AppSteps(a, item.Side);
            if (item.Windows is { } windows && AppRestart.Can(a, windows))
                list.Insert(0, RestartAction(a, windows));
            list.Add(new ActionItem { Title = Tr("이름 바꾸기 (Bloom에서만)", "Rename (in Bloom only)"), Glyph = G.Tag, Group = ActionGroup.Bloom, StayOpen = true, Run = () => host.Window.StartForm(AppNameForm(a)) });
            if (a.Name != a.Original && a.Original.Length > 0)
                list.Add(new ActionItem { Title = Tr($"원래 이름으로 ({a.Original})", $"Restore original name ({a.Original})"), Glyph = G.Refresh, Group = ActionGroup.Bloom, Run = () => { AppNames.Set(a.Id, null); host.AppsChanged(); } });
            if (UninstallAction(a) is { } remove) list.Add(remove);
            return list;
        };
        return item;
    }

    /// What one does with an app besides opening it: the first of its 더보기 and the buttons under its preview. Nothing here
    /// is looked up on the disk or in the registry, as the uninstaller at 더보기's end is.
    private static List<ActionItem> AppSteps(AppEntry a, ActionItem? admin)
    {
        var list = new List<ActionItem>();
        if (admin is not null) list.Add(admin);
        if (a.Source == "uwp") return list;
        list.Add(new ActionItem { Title = Tr("파일 위치 열기", "Open file location"), Keys = "Ctrl+Enter", Glyph = G.Folder, Run = () => Launch.Reveal(a.Target is { } t && File.Exists(t) ? t : a.Path) });
        list.Add(new ActionItem { Title = Tr("경로 복사", "Copy path"), Keys = "Ctrl+Shift+C", Glyph = G.Copy, Run = () => Launch.Copy(a.Target ?? a.Path) });
        return list;
    }

    private static readonly Dictionary<string, string?> Aliases = new(StringComparer.OrdinalIgnoreCase);

    /// A Store app's command alias (%LOCALAPPDATA%\Microsoft\WindowsApps\<package family>\*.exe), which Windows can
    /// start as administrator; null when the package has none. Looked up once per package.
    private static string? StoreAlias(string path)
    {
        // shell:AppsFolder\Microsoft.PowerShell_8wekyb3d8bbwe!App → Microsoft.PowerShell_8wekyb3d8bbwe
        int slash = path.LastIndexOf('\\'), bang = path.IndexOf('!', StringComparison.Ordinal);
        if (slash < 0 || bang <= slash + 1) return null;
        string family = path[(slash + 1)..bang];
        lock (Aliases)
        {
            if (Aliases.TryGetValue(family, out var known)) return known;
            string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Microsoft", "WindowsApps", family);
            string? exe = null;
            try
            {
                if (Directory.Exists(dir)) exe = Directory.EnumerateFiles(dir, "*.exe").FirstOrDefault();
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // no alias to offer
            }
            return Aliases[family] = exe;
        }
    }

    /// The name Bloom shows for an app; the shortcut keeps its own, and the old name still finds it.
    public FormSpec AppNameForm(AppEntry a)
    {
        string original = a.Original.Length > 0 ? a.Original : a.Name;
        var f = new FormSpec { Title = Tr("이름 바꾸기 (Bloom에서만)", "Rename (in Bloom only)") };
        f.Fields.Add(new FormField
        {
            Label = Tr("이름", "Name"),
            Hint = Tr($"Bloom에서 보일 이름. 비우면 원래 이름 ({original})", $"Display name in Bloom. Leave blank for original ({original})"),
            Value = a.Name,
            Optional = true,
            Check = v => (v.Trim(), null),
        });
        f.Done = form =>
        {
            string name = form[0];
            AppNames.Set(a.Id, name.Length == 0 || name == original ? null : name);
            host.AppsChanged();
            host.Window.Go(Mode.Root);
            host.Window.ShowToast(name.Length == 0 || name == original ? Tr($"‘{original}’ 원래 이름 복원 완료", $"Restored original name ‘{original}’") : Tr($"‘{original}’ → ‘{name}’ (Bloom에서만)", $"‘{original}’ → ‘{name}’ (in Bloom only)"));
        };
        return f;
    }

    public ResultItem FromSys(SysEntry e)
    {
        var item = new ResultItem
        {
            Id = e.Id,
            Kind = e.Kind == "cmd" ? ItemKind.Command : e.Kind == "folder" ? ItemKind.Folder : ItemKind.Setting,
            Title = e.Title,
            Subtitle = e.Subtitle,
            Accessory = e.Kind switch { "cmd" => Tr("명령", "Command"), "setting" => Tr("설정", "Settings"), "tool" => Tr("도구", "Tool"), _ => Tr("폴더", "Folder") },
            Data = e,
            AsFavorite = new Favorites.Entry { Id = e.Id, Kind = e.Kind, Title = e.Title, Subtitle = e.Subtitle, Target = e.Target },
        };
        item.Icon = e.Kind switch
        {
            "cmd" => IconSpec.Of(e.Glyph, e.Id == "cmd:ai"),
            "setting" => e.Icon is { } own ? IconSpec.Shell(own) : IconSpec.Shell(SystemItems.SettingsApp, "settings-app"),
            "tool" => IconSpec.Shell(ToolPath(e.Target)),
            _ => IconSpec.Shell(e.Target),
        };
        if (e.Kind == "setting" && HasSwitchState(e.Target) && Features.On("system"))
            item.Accessory = SwitchState(e.Target);
        if (e.Kind == "cmd")
        {
            item.PrimaryLabel = Acts(e.Id) ? Tr("실행", "Run") : Tr("열기", "Open");
            item.Run = () => host.RunCommand(e.Id);
            item.StayOpen = e.Id is "cmd:ai" or "cmd:lab" or "cmd:layout" or "cmd:winget" or "cmd:threads" or "cmd:files" or "cmd:clipboard" or "cmd:calendar" or "cmd:quicklinks" or "cmd:commands" or "cmd:processes" or "cmd:lens" or "cmd:pin" or "cmd:capture" or "cmd:record" or "cmd:timer" or "cmd:color" or "cmd:space" or "cmd:settings" or "cmd:welcome" or "cmd:export" or "cmd:import" or "cmd:reindex" or "cmd:restart" or "cmd:shutdown"
                or "cmd:windows" or "cmd:emoji" or "cmd:recent" or "cmd:captures" or "cmd:system" or "cmd:quick" or "cmd:notes" or "cmd:player" or "cmd:tools";
        }
        else
        {
            item.Run = () =>
            {
                Usage.Touch(e.Id);
                Launch.Open(e.Kind == "tool" ? ToolPath(e.Target) : e.Target, e.Args);
            };
            if (e.Kind == "tool")
            {
                item.Side = new ActionItem { Title = Tr("관리자 권한으로 실행", "Run as administrator"), Keys = "Ctrl+Shift+Enter", Glyph = G.Shield, Run = () => Launch.Open(ToolPath(e.Target), e.Args, "runas") };
                item.MoreActions = () => new List<ActionItem> { item.Side };
            }
            else if (e.Kind == "folder" && SystemItems.PathOf(e) is { } path)
            {
                item.ReadDetail = () =>
                {
                    var d = PathDetail(path(), true);
                    d.Title = e.Title; // Windows shows it by that name too, whatever the folder is called on the disk
                    return d;
                };
                item.Steps = () => PathSteps(path(), true);
                item.MoreActions = () => path() is { Length: > 0 } dir ? PathActions(dir, true) : [];
            }
        }
        return item;
    }

    /// A command that does something at once; the others open a view or a window of Bloom.
    private static bool Acts(string id) => id is "cmd:lens" or "cmd:capture" or "cmd:pin" or "cmd:record" or "cmd:export" or "cmd:import" or "cmd:reindex" or "cmd:lock" or "cmd:restart" or "cmd:shutdown" or "cmd:quit";

    private static string ToolPath(string exe)
    {
        string sys = Path.Combine(Environment.SystemDirectory, exe);
        return File.Exists(sys) ? sys : exe;
    }

    /// A file Everything found for `typed`: Ctrl+K offers that search in the Everything window too.
    public ResultItem FromFile(EvItem f, bool detail, string? typed = null) => FromPath(f.FullPath, f.IsFolder, detail ? f : null, typed);

    public ResultItem FromPath(string path, bool folder, EvItem? info = null, string? typed = null)
    {
        long size = info?.Size ?? -1;
        DateTime? modified = info?.Modified;
        string name = Path.GetFileName(path.TrimEnd('\\'));
        if (name.Length == 0) name = path;
        string dir = Path.GetDirectoryName(path.TrimEnd('\\')) ?? "";
        string ext = folder ? "" : Path.GetExtension(path).ToLowerInvariant();
        string iconKey = folder ? "folder:" : ext is ".exe" or ".lnk" or ".ico" or ".url" or ".appref-ms" or "" ? path.ToLowerInvariant() : "ext:" + ext;
        string id = (folder ? "folder:" : "file:") + path.ToLowerInvariant();
        var item = new ResultItem
        {
            Id = id,
            Kind = folder ? ItemKind.Folder : ItemKind.File,
            Title = name,
            Subtitle = Short(dir),
            FolderLine = true,
            Accessory = info is null ? (folder ? Tr("폴더", "Folder") : Tr("파일", "File")) : modified is { } changed ? WhenBrief(changed) : null,
            Icon = IconSpec.Shell(folder ? path : path, iconKey),
            Data = path,
            DragPath = ext == ".exe" ? path : null,
            AsFavorite = new Favorites.Entry { Id = id, Kind = folder ? "folder" : "file", Title = name, Subtitle = Short(dir), Target = path },
            ReadDetail = () => PathDetail(path, folder, size, modified),
        };
        item.Run = () =>
        {
            Usage.Touch(id);
            host.OpenFile(path); // a .md one in Bloom's document window when Bloom is Windows' app for it
        };
        if (ext is ".exe" or ".bat" or ".cmd" or ".msi" or ".lnk")
            item.Side = new ActionItem { Title = Tr("관리자 권한으로 실행", "Run as administrator"), Keys = "Ctrl+Shift+Enter", Glyph = G.Shield, Run = () => Launch.RunAsAdmin(path) };
        item.Steps = () => PathSteps(path, folder);
        item.MoreActions = () =>
        {
            var list = PathActions(path, folder);
            if (folder) list.Add(new ActionItem { Title = Tr("이 폴더 크기 보기 (Space Cleaner)", "View folder size (Space Cleaner)"), Glyph = G.Folder, Run = () => host.OpenSpace(path) });
            if (item.Side is { } admin) list.Insert(1, admin);
            if (!folder && DocFile.IsMarkdown(path) && Features.On("docs"))
                list.Insert(0, new ActionItem { Title = Tr("Bloom으로 보기", "View in Bloom"), Glyph = G.Page, Run = () => { Usage.Touch(id); host.OpenDoc(path); } });
            if (!folder && AudioFiles.IsAudio(path) && Features.On("player"))
            {
                list.Insert(0, new ActionItem
                {
                    Title = Tr("대기열에 추가", "Add to Queue"),
                    Glyph = G.Add,
                    StayOpen = true,
                    Run = () =>
                    {
                        MusicPlayer.Enqueue(path);
                        host.Window.ShowToast(Tr($"‘{name}’ 대기열에 추가 요청, {PlayerWays.NameOf(MusicPlayer.Way)}", $"Queued ‘{name}’, {PlayerWays.NameOf(MusicPlayer.Way)}"));
                    },
                });
                list.Insert(0, new ActionItem { Title = Tr("미니 플레이어로 재생", "Play in Mini Player"), Glyph = PlayerGlyph.Play, Run = () => { Usage.Touch(id); host.Tools.Open("player"); MusicPlayer.Play(path); } });
            }
            if (!folder && Playlists.IsPlaylist(path) && Features.On("player") && !MusicPlayer.External)
            {
                list.Insert(0, new ActionItem { Title = Tr("대기열에 추가", "Add to Queue"), Glyph = G.Add, Run = () => { host.Tools.Open("player"); MusicPlayer.OpenPlaylist(path, true); } });
                list.Insert(0, new ActionItem { Title = Tr("미니 플레이어로 재생", "Play in Mini Player"), Glyph = PlayerGlyph.Play, Run = () => { Usage.Touch(id); host.Tools.Open("player"); MusicPlayer.OpenPlaylist(path); } });
            }
            list.AddRange(FileActions(path, name, folder));
            if (typed?.Trim() is { Length: > 0 } search)
                list.Add(new ActionItem { Title = Tr($"Everything에서 ‘{search}’ 찾기", $"Search ‘{search}’ in Everything"), Glyph = G.Search, Run = () => host.OpenEverything(search) });
            if (ext is ".ps1" or ".bat" or ".cmd" or ".exe")
                list.Add(new ActionItem { Title = Tr("사용자 명령에 추가…", "Add to custom commands…"), Glyph = G.Bolt, StayOpen = true, Run = () => host.Window.StartForm(CommandForm("script", null, $"\"{path}\"")) });
            return list;
        };
        return item;
    }

    private List<ActionItem> PathActions(string path, bool folder)
    {
        var list = PathSteps(path, folder);
        AddFileItself(list, path, folder);
        return list;
    }

    /// What one does with a file or folder besides opening it: the first of its 더보기 and the buttons under its preview.
    private List<ActionItem> PathSteps(string path, bool folder)
    {
        var list = new List<ActionItem>
        {
            new() { Title = Tr("폴더에서 보기", "Show in folder"), SideLabel = folder ? null : Tr("폴더 열기", "Open folder"), Keys = "Ctrl+Enter", Glyph = G.Folder, Run = () => Launch.Reveal(path) },
            new() { Title = Tr("경로 복사", "Copy path"), Keys = "Ctrl+Shift+C", Glyph = G.Copy, Run = () => Launch.Copy(path) },
        };
        if (!folder && Features.On("chat")) // the chat takes files, not folders
            list.Add(new ActionItem
            {
                Title = Tr("이 파일로 AI에게 묻기", "Ask AI about this file"),
                SideLabel = Tr("AI에게 묻기", "Ask AI"),
                Keys = host.Window.Mode == Mode.Root ? null : "Tab", // on the search line Tab asks the words typed
                Glyph = G.Sparkle,
                StayOpen = true,
                Run = () =>
                {
                    host.Window.ShowChat(host.Chats.New());
                    host.Window.Attach([path]);
                },
            });
        return list;
    }

    public static string Size(long b) => b switch
    {
        < 1024 => $"{b} B",
        < 1024 * 1024 => $"{b / 1024.0:0.#} KB",
        < 1024L * 1024 * 1024 => $"{b / 1024.0 / 1024:0.#} MB",
        _ => $"{b / 1024.0 / 1024 / 1024:0.##} GB",
    };

    public static string Ago(DateTime t) => TimeWords.Ago(t, DateTime.Now);

    public static string Short(string dir)
    {
        string home = Paths.Home;
        if (dir.StartsWith(home, StringComparison.OrdinalIgnoreCase)) return "~" + dir[home.Length..];
        return dir;
    }

    public ResultItem FromUrl(string url, string title, string? sub, ItemKind kind, string accessory)
    {
        string? h = Web.HostOf(url);
        string id = "url:" + url;
        var item = new ResultItem
        {
            Id = id,
            Kind = kind,
            Title = title,
            Subtitle = sub,
            Accessory = accessory,
            Icon = IconSpec.Of(G.Globe),
            Data = url,
            PrimaryLabel = Tr("열기", "Open"),
            AsFavorite = new Favorites.Entry { Id = id, Kind = "url", Title = title, Subtitle = h, Target = url },
        };
        item.Run = () =>
        {
            Usage.Touch(id);
            Web.Open(url);
        };
        item.MoreActions = () =>
        {
            var list = LinkActions(url);
            list.Add(new() { Title = Tr("사이트 바로 가기로 저장", "Save as site shortcut"), Glyph = G.Add, StayOpen = true, Run = () => host.Window.StartForm(QuicklinkForm(null, url, title)) });
            return list;
        };
        return item;
    }

    /// An alternative to Open only when Bloom would use a browser of its own.
    private static List<ActionItem> LinkActions(string url, string? usageId = null)
    {
        var list = new List<ActionItem>();
        if (Web.Picked is not null && !url.StartsWith("mailto:", StringComparison.OrdinalIgnoreCase))
            list.Add(new()
            {
                Title = Tr("Windows 기본 브라우저로 열기", "Open in Windows default browser"),
                Keys = "Ctrl+Enter",
                Glyph = G.NewWindow,
                Run = () =>
                {
                    if (usageId is not null) Usage.Touch(usageId);
                    Web.Open(url, defaultBrowser: true);
                },
            });
        list.Add(new() { Title = Tr("링크 복사", "Copy link"), Keys = "Ctrl+Shift+C", Glyph = G.Link, Run = () => Launch.Copy(url) });
        return list;
    }

    private ResultItem? FromId(string id)
    {
        if (id.StartsWith("app:", StringComparison.Ordinal) || id.StartsWith("uwp:", StringComparison.Ordinal))
        {
            var a = Apps.Apps.FirstOrDefault(x => x.Id == id);
            return a is null ? null : FromApp(a);
        }
        if (id.StartsWith("file:", StringComparison.Ordinal)) return null; // only favorites keep file paths with case
        if (id.StartsWith("url:", StringComparison.Ordinal)) return null;
        if (id.StartsWith("ql:", StringComparison.Ordinal))
            return Quicklinks.Current.Items.FirstOrDefault(x => "ql:" + x.Id == id) is { TakesQuery: false } ql ? FromQuicklink(ql, null) : null;
        var s = SystemItems.Find(id);
        return s is null || s.Kind == "cmd" ? null : FromSys(s);
    }

    /// The rows of 다른 곳에서 찾기, which ask with the line typed (Engine.Preview shows it large).
    internal const string AskId = "ai:ask", AskNewId = "ai:ask-new", WebId = "web:search", FindFilesId = "files:find";

    /// "AI에게 묻기" (Tab): in the conversation Tab picks up, named, or a new one.
    internal ResultItem AiItem(string q, ChatThread? continued) => new()
    {
        Id = AskId,
        Kind = ItemKind.Ai,
        Title = Tr("AI에게 묻기", "Ask AI"),
        Subtitle = continued is null ? AiModels.Maker(AiModels.DefaultModel()) : Tr($"{continued.Title}에 이어서", $"Continue {continued.Title}"),
        AccessoryKeys = "Tab",
        Icon = IconSpec.Of(G.Sparkle, true),
        PrimaryLabel = Tr("묻기", "Ask"),
        StayOpen = true,
        Run = () => host.Ask(q, null),
    };

    /// "새 대화로 묻기" (Shift+Tab), shown while Tab would pick up an earlier conversation.
    private ResultItem AiNewItem(string q) => new()
    {
        Id = AskNewId,
        Kind = ItemKind.Ai,
        Title = Tr("새 대화로 묻기", "Ask in a new chat"),
        Subtitle = AiModels.Maker(AiModels.DefaultModel()),
        AccessoryKeys = "Shift+Tab",
        Icon = IconSpec.Of(G.Add),
        PrimaryLabel = Tr("묻기", "Ask"),
        StayOpen = true,
        Run = () => host.Ask(q, null, fresh: true),
    };

    public static string ModelName(string m) => AiModels.Name(m);

    private static ResultItem WebItem(string q) => new()
    {
        Id = WebId,
        Kind = ItemKind.WebSearch,
        Title = Tr("웹 검색", "Search the web"),
        Subtitle = Web.EngineName,
        Icon = IconSpec.Of(G.Globe),
        PrimaryLabel = Tr($"{Web.BrowserName}에서 검색", $"Search in {Web.BrowserName}"),
        Run = () => Web.Search(q),
    };

    private ResultItem FindFilesItem(string q) => new()
    {
        Id = FindFilesId,
        Kind = ItemKind.Command,
        Title = Tr("파일 찾기", "Find files"),
        Subtitle = "Everything",
        Icon = IconSpec.Of(G.Search),
        PrimaryLabel = Tr("찾기", "Search"),
        StayOpen = true,
        Run = () => host.OpenView(Mode.Files, q),
    };
}
