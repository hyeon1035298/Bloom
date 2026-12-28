using System;
using System.Collections.Generic;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// An app found by a search while it has windows open: its row says how many, Enter goes to the one used last and
/// Shift+Enter opens another. Everywhere else (the home, a saved line) an app is opened.
internal sealed partial class Engine
{
    /// The keys that open an app anew while Enter goes to its window; on any other row they are Enter.
    internal const string AnewKeys = "Shift+Enter";

    /// The apps among `results` with the windows open now, from the list the search has at hand.
    private void GiveWindows(List<ResultItem> results)
    {
        if (!Features.On("windows")) return;
        List<OpenWindow>? open = null;
        foreach (var item in results)
        {
            if (item.Data is not AppEntry app) continue;
            open ??= OpenWindows.List();
            GiveWindows(item, AppWindows.Of(app, Apps.Apps, open), GoTo);
        }
    }

    /// `item`, an app, with `windows` of its own (front to back; none: it stays as it is). `go`: to the front with a
    /// window. A window can close while the launcher shows it: the next one is gone to then, and with none left the app is
    /// opened. One that Windows does not let come to the front is still there, so no second one is opened beside it.
    internal static void GiveWindows(ResultItem item, List<OpenWindow> windows, Func<IntPtr, WindowAnswer> go)
    {
        if (windows.Count == 0 || item.Run is not { } open) return;
        item.Windows = windows;
        item.Accessory = windows[0].OtherDesktop ? OtherDesktop : Tr($"열린 창 {windows.Count}개", $"{windows.Count} open");
        item.PrimaryLabel = Tr("창으로 이동", "Go to window");
        item.Run = () =>
        {
            foreach (var window in windows)
            {
                if (go(window.Handle) == WindowAnswer.Gone) continue;
                Usage.Touch(item.Id);
                return;
            }
            open();
        };
        var anew = new ActionItem { Title = Tr("새 창 열기", "Open new window"), Keys = AnewKeys, Glyph = G.Add, Run = open };
        item.Steps = Before(anew, item.Steps);
        item.MoreActions = Before(anew, item.MoreActions);
    }

    private static Func<List<ActionItem>> Before(ActionItem first, Func<List<ActionItem>>? others) => () => [first, .. others?.Invoke() ?? []];
}
