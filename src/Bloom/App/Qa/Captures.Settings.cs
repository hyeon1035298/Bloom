using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using Bloom.Core;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set settings`: the settings window at the size it opens in, every category's page in each 스타일 and theme,
/// 모양 gone to from the page's head, a filter, and the narrowest window. One window follows every switch of style and
/// theme, as an open one does. The style and theme are put back afterwards.
internal static partial class Captures
{
    private static async Task SettingsScreens(Host host, Launcher w, string dir)
    {
        var s = Settings.Current;
        string was = s.UiStyle, wasTheme = s.Theme;
        bool notices = s.Notices;
        s.Notices = false;
        var sw = new SettingsWindow(host) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -32000, Top = -32000, ShowActivated = false };
        sw.Show();
        async Task Save(string name)
        {
            await Task.Delay(300);
            await SaveSettings(sw, Path.Combine(dir, $"{Lang.Code}-{name}.png"));
        }
        try
        {
            foreach (string style in DrawnStyles)
                foreach (string theme in new[] { "dark", "light" })
                {
                    s.Theme = theme;
                    SettingEffects.UiStyle(style);
                    string p = $"{style}-{theme}";
                    foreach (string page in new[] { "general", "theme", "motion", "launcher", "features", "shortcuts", "ai", "accounts", "mcp", "notices", "tools", "addons", "data", "about" })
                    {
                        sw.Page(page);
                        await Save($"{p}-{page}");
                    }
                    sw.Page("general");
                    for (int i = 0; i < 2; i++) sw.ViewForQa.HandleKey(Key.Down);
                    await Save($"{p}-general-chosen");
                    sw.Page("theme");
                    sw.GroupForQa(SettingsView.ThemeClear);
                    await Save($"{p}-theme-clear");
                    foreach (var (page, group, name) in new[] { ("features", Tr("창과 도구", "Windows and tools"), "features-tools"), ("tools", Tr("미니 플레이어", "Mini Player"), "tools-player") })
                    {
                        sw.Page(page);
                        sw.GroupForQa(group);
                        await Save($"{p}-{name}");
                    }
                    sw.Page("launcher");
                    sw.GroupForQa(Tr("홈 블록", "Home Blocks"));
                    for (int i = 0; i < 40 && !sw.ViewForQa.HomePictureDoneForQa; i++) await Task.Delay(50);
                    await Save($"{p}-home-blocks");
                    foreach (string fold in new[] { "blocks", "order" }) sw.ViewForQa.UnfoldForQa(fold, true, "launcher");
                    sw.Page("launcher");
                    foreach (var (group, name) in new[] { (Tr("홈 블록", "Home Blocks"), "blocks"), (ResultOrder.GroupTitle, "order") })
                    {
                        sw.GroupForQa(group);
                        await Save($"{p}-launcher-{name}-open");
                    }
                    foreach (string fold in new[] { "blocks", "order" }) sw.ViewForQa.UnfoldForQa(fold, false, "launcher");
                    s.Notices = true; // the page as with the switch on; nothing is watched for it
                    sw.Page("notices");
                    await Save($"{p}-notices-on");
                    s.Notices = false;
                    foreach (var (name, words) in new[] { ("filter", Tr("색", "color")), ("filter-limit", Tr("한도", "limit")), ("filter-none", "zzqx"), ("filter-letter", Tr("색", "c")) })
                    {
                        sw.Filter(words);
                        await Save($"{p}-{name}");
                    }
                    // the last line of one letter's lines opens what it found by chance
                    sw.ViewForQa.HandleKey(Key.Up);
                    await Save($"{p}-filter-fold");
                    sw.ViewForQa.HandleKey(Key.Enter);
                    await Save($"{p}-filter-unfolded");
                    sw.Filter("");
                    var (width, height) = (sw.Width, sw.Height);
                    (sw.Width, sw.Height) = (sw.MinWidth, sw.MinHeight);
                    sw.Page("launcher");
                    await Save($"{p}-narrow");
                    sw.GroupForQa(Tr("홈 블록", "Home Blocks"));
                    await Save($"{p}-home-blocks-narrow");
                    sw.Page("notices");
                    await Save($"{p}-notices-narrow");
                    (sw.Width, sw.Height) = (width, height);
                }
            // what 홈 편집 and 완성된 홈 on 홈 블록 open; not in a launcher this run would first have to put on a monitor
            foreach (var (name, finished) in new[] { ("edit-home", false), ("finished-homes", true) })
            {
                if (!w.IsShowing) break;
                w.EditHome(finished);
                await Snap(w, dir, $"{Lang.Code}-{name}");
            }
            if (w.HomeEditing) w.ToggleHomeEdit();
            // the launcher's own search finds the same lines, with what to switch on first
            await Shot(w, dir, $"{Lang.Code}-launcher-limit", Mode.Root, Tr("한도 임박", "Limit almost reached"), 700);
        }
        finally
        {
            s.Notices = notices;
            s.Theme = wasTheme;
            SettingEffects.UiStyle(was);
            sw.Close();
        }
    }
}
