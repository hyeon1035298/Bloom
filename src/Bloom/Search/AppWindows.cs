using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using Bloom.Native;

namespace Bloom.Search;

/// Which open windows belong to which app of the index: by the AppUserModelID both carry, else by the program the
/// shortcut starts, else by the folder of a launcher stub. Where two apps could own a window none does: going to
/// another app's window is worse than opening the app.
internal static partial class AppWindows
{
    /// The windows of `app` among `open`, in their order (front to back). `apps`: the whole index, for what else could own
    /// them; looked through only for a window this app could own.
    public static List<OpenWindow> Of(AppEntry app, IReadOnlyList<AppEntry> apps, IReadOnlyList<OpenWindow> open)
    {
        var own = new List<OpenWindow>();
        string? named = IdOf(app, apps);
        foreach (var window in open)
            if (Owns(app, named, apps, window)) own.Add(window);
        return own;
    }

    /// The window used last of the app Windows' media sessions name `id`: the AppUserModelID its windows carry, else its
    /// program, by name alone ("Spotify.exe") or with a folder; null when it has none open.
    public static OpenWindow? OfSession(string id, IReadOnlyList<OpenWindow> open) =>
        open.FirstOrDefault(w => Same(w.AppId, id)) ?? open.FirstOrDefault(w => w.Exe is { } exe && Same(Path.GetFileName(exe), Path.GetFileName(id)));

    /// The AppUserModelID that means `app` and no other of the index: a shortcut that starts its program with arguments
    /// has none where another of the same name starts it in another way (a browser's profiles).
    public static string? IdOf(AppEntry app, IReadOnlyList<AppEntry> apps) =>
        app is { AppId: { } id, Arguments: not null } && apps.Any(a => Same(a.AppId, id) && !Same(a.Arguments, app.Arguments)) ? null : app.AppId;

    /// The program an app starts; null where nothing says (a Store app, a web shortcut).
    public static string? ProgramOf(AppEntry app) => app.Target is { Length: > 0 } target ? target : IsExplorer(app) ? ExplorerPath : null;

    private static bool Owns(AppEntry app, string? named, IReadOnlyList<AppEntry> apps, OpenWindow window)
    {
        if (window.AppId is { } id && named is not null) return Same(id, named);
        if (window.Exe is not { } exe || ProgramOf(app) is not { } program) return false;
        bool itself = Same(program, exe);
        if (!itself && !Starts(program, exe)) return false;
        if (window.AppId is { } carried && apps.Any(a => a.AppId is { } other && Same(carried, other))) return false; // another app's by name
        if (IsExplorer(app)) return itself; // its folders are its own, whatever else starts it with a folder
        return itself ? OwnsProgram(app, apps, window) : OwnsFolder(app, apps, program, exe);
    }

    /// The window is of the very program the shortcut starts. Arguments make another app of one program (a browser's web
    /// apps, a terminal's profiles), and nothing in the window tells which: only a program no shortcut starts with
    /// arguments is the app's, those aside whose windows would carry another name than this one does.
    private static bool OwnsProgram(AppEntry app, IReadOnlyList<AppEntry> apps, OpenWindow window) =>
        app.Arguments is null && !apps.Any(a => a.Arguments is not null && a.Target is { } target && Same(target, window.Exe!) && (window.AppId is null || a.AppId is null));

    /// A stub in the folder of the app: its own when nothing else in the index starts from there or starts that very
    /// program, or when it names the program it starts.
    private static bool OwnsFolder(AppEntry app, IReadOnlyList<AppEntry> apps, string program, string exe)
    {
        if (app.Arguments?.Contains(Path.GetFileName(exe), StringComparison.OrdinalIgnoreCase) == true) return true;
        if (apps.Any(a => Same(a.Target, exe))) return false;
        string? folder = Path.GetDirectoryName(program);
        return !apps.Any(a => a.Target is { } target && Same(Path.GetDirectoryName(target), folder)
            && (!Same(target, program) || !string.Equals(a.Arguments, app.Arguments, StringComparison.OrdinalIgnoreCase)));
    }

    /// Whether `program` is a stub that starts `exe`: an updater over its folder of one version ("Update.exe" over
    /// "app-1.0.9\Chat.exe", "current\Chat.exe"), or a launcher beside it that has its name ("draw-launcher.exe",
    /// "draw.exe").
    private static bool Starts(string program, string exe)
    {
        string? above = Path.GetDirectoryName(program), folder = Path.GetDirectoryName(exe);
        if (above is null || folder is null) return false;
        if (Same(above, folder))
        {
            string stub = Path.GetFileNameWithoutExtension(program);
            int word = stub.IndexOf("launcher", StringComparison.OrdinalIgnoreCase);
            return word > 0 && Same(stub[..word].TrimEnd('-', '_', ' '), Path.GetFileNameWithoutExtension(exe));
        }
        return Same(Path.GetDirectoryName(folder), above) && (Same(Path.GetFileName(folder), "current") || Version().IsMatch(Path.GetFileName(folder)));
    }

    private static readonly string ExplorerPath = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

    private static bool IsExplorer(AppEntry app) => app.AppId is { } id && Same(id, AppIds.Explorer);

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// "2.1.0", "v2.1", "app-1.0.9"; not a name that has a number in it.
    [GeneratedRegex(@"^(app-)?v?\d+\.\d+", RegexOptions.IgnoreCase)]
    private static partial Regex Version();
}
