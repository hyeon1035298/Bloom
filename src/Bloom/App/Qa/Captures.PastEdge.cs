using System.Linq;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

internal static partial class Captures
{
    /// `--qa-set past`: the tab of the quick AI's earlier conversations and the panel it grows into, in each 스타일 and
    /// theme with the sidebar open and hidden: what they grow out of, and where that ends.
    private static async Task PastEdgeScreens(Host host, Launcher w, string dir)
    {
        const double width = 1291, height = 1066;
        var s = Settings.Current;
        var saved = (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden);
        var talk = QuickTalk();
        var kept = host.Chats.Threads.ToList(); // the profile's own, away for the pictures
        host.Chats.Threads.Clear();
        host.Chats.Threads.AddRange(QuickPast());
        try
        {
            (w.Width, w.Height) = (width, height);
            foreach (string style in DrawnStyles)
                foreach (bool hidden in new[] { false, true })
                {
                    (s.UiStyle, s.HomeSidebarHidden) = (style, hidden);
                    UiStyle.RaiseChanged();
                    foreach (string theme in new[] { "dark", "light" })
                    {
                        Theme.Apply(theme);
                        w.ShowChat(talk);
                        await Task.Delay(300); // laid out in this size and style first: either change closes the panel
                        string name = $"{style}-{theme}-{(hidden ? "hidden" : "open")}";
                        await Snap(w, dir, name + "-tab");
                        w.PastForQa(true, 1);
                        await Task.Delay(500); // grown
                        await Snap(w, dir, name + "-panel");
                        w.PastForQa(false);
                    }
                }
        }
        finally
        {
            w.PastForQa(false);
            host.Chats.Threads.Clear();
            host.Chats.Threads.AddRange(kept);
            w.Go(Mode.Root);
            (w.Width, w.Height, s.UiStyle, s.HomeSidebarHidden) = saved;
            Theme.Apply(s.Theme);
            UiStyle.RaiseChanged();
        }
    }
}
