using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using Bloom.Core;
using Bloom.Native;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set homethrow`: 홈 편집's blocks dragged out of the launcher, in the style and the theme of the settings: a card,
    /// a list, a part of the token blocks, one back over the home, and the home after one was let go out there.
    /// homethrow.txt: what a step should have come to.
    private static Task HomeThrowScreens(Host host, Launcher w, string dir) => OnMadeUpHome(host, w, dir, "homethrow", async (_, check) =>
    {
        async Task Out(string name, string key, double fx, double fy, bool part = false)
        {
            w.HoldForQa(key, card: false, fx, fy, part);
            await Task.Delay(400);
            check($"{name}: it is out of the launcher", w.ThrownForQa is not null);
            SaveWithThrown(w, Path.Combine(dir, name + ".png"));
        }
        SetHome(EditedHome);
        w.Go(Mode.Root, "");
        w.Refresh(true);
        await Task.Delay(400);
        w.ToggleHomeEdit();
        await Task.Delay(300);
        await Out("t01-card", Home.SystemKey, 1.12, 0.3);
        await Out("t02-list", "clipboard", -0.12, 0.6);
        await Out("t03-part", "tokenchart", 1.12, 0.5, part: true);
        w.HoldForQa("clipboard", card: false, 0.5, 0.4);
        check("back over the home it is held as before", w.ThrownForQa is null);
        await Snap(w, dir, "t04-back");
        w.HoldForQa("clipboard", card: false, 1.12, 0.4);
        w.DropForQa();
        await Task.Delay(300);
        check("let go out there it is off the home", !Home.IsOn("clipboard"));
        await Snap(w, dir, "t05-gone");
        w.UndoForQa();
        check("and taken back", Home.IsOn("clipboard"));
        w.ToggleHomeEdit();
    });

    /// The launcher, and the window of what is held out of it.
    private static void SaveWithThrown(Launcher w, string path)
    {
        var parts = new List<(FrameworkElement, Win32.RECT)>();
        Win32.GetWindowRect(w.Handle, out var at);
        parts.Add((w.FrameForQa, at));
        if (w.ThrownForQa is { Content: FrameworkElement thrown } window)
        {
            Win32.GetWindowRect(new WindowInteropHelper(window).Handle, out var there);
            parts.Add((thrown, there));
        }
        Shots.SaveGroup(parts, path);
    }
}
