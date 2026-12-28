using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using Bloom.Addons;
using Bloom.App;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > 애드온: every add-on with its switch and its host's status, and a page of its own under it in the list (the
/// line opens it). First the taskbar add-on (PillTaskbar), then the others Bloom's catalog lists (AddonHub.Listed), each
/// downloaded on its line (SettingsView.AddonDownload), then the ones the user put in Bloom's user-addons folder themselves
/// (AddonStore.User). The taskbar add-on's page is laid out by Bloom while it is on
/// (SettingsView.Taskbar); every other's is drawn from the settings its schema describes (SettingsView.AddonSettings).
internal sealed partial class SettingsView
{
    /// The tests: hand-made add-ons in place of the catalog's and the user's.
    private IReadOnlyList<Addon>? listedAddons, userAddons;
    private readonly AddonPageStatuses addonStatuses = new();

    /// One add-on as its line and its page show it. A null body uses its schema, if it has settings.
    private sealed record AddonView(Addon Addon, string Name, string About, char Glyph, AddonStatus Status, Action<bool, Switch> Set, Action? Body);

    private void PageAddons(Settings s, string filter)
    {
        var taskbar = taskbarAddon ?? AddonHub.Taskbar;
        var listed = listedAddons ?? AddonHub.Listed.ToList();
        var users = userAddons ?? AddonHub.Users.ToList();
        string taskbarName = Tr("작업표시줄", "Taskbar");
        // each add-on's own page is listed under this one, also while a page of another kind is open: by name alone then,
        // as a status reads its host's files
        if (collected is null && filter.Length == 0 && !OnAddonPages)
        {
            Page("addons", Tr("애드온", "Add-ons"), G.Plug, "", filter);
            Page(AddonPageKey(taskbar.Id), taskbarName, G.Screen, "", filter, "addons");
            foreach (var addon in listed) Page(AddonPageKey(addon.Id), ListedName(addon), G.Plug, "", filter, "addons");
            foreach (var addon in users) Page(AddonPageKey(addon.Id), UserName(addon), G.Plug, "", filter, "addons");
            return;
        }
        // their latest releases, read once a day while the page is drawn, so 업데이트 (n) counts one that is off too (not
        // for QA pictures or the recording mode, whose page stays the same whatever GitHub holds)
        if (collected is null && taskbarAddon is null && listedAddons is null && host.Opt.CaptureDir is null && !host.Opt.Demo)
            AddonHub.Look(listed.Prepend(taskbar));
        Page("addons", Tr("애드온", "Add-ons"), G.Plug,
            Tr("애드온은 Bloom이 함께 실행하는 별도 프로그램이며, 여기서 하나씩 켜고 끕니다.", "Add-ons are separate programs launched by Bloom that you can turn on or off individually."), filter);
        var views = new List<AddonView>();
        // one button beside the title for the add-ons Bloom downloads (the user's own have no releases to read), and what
        // it found under it
        Header(Tr("애드온 목록", "All add-ons"), addonCheck is { Length: > 0 } found ? found : null,
            AddonHub.Offered ? (AddonCheckLabel(addonCheck == "", addonUpdating, listed.Prepend(taskbar).Count(IsNewer)), () => CheckAddons(views.Where(v => !v.Addon.User).ToList())) : null);

        string taskbarAbout = Tr("작업표시줄을 가운데 알약 모양으로 바꿉니다", "Turns the taskbar into a centered pill shape");
        Action<bool, Switch> setTaskbar = (v, sw) => SetAddon(taskbar, v, sw);
        var status = AddonLine(s, taskbar, taskbarName, taskbarAbout, G.Screen, setTaskbar, filter);
        views.Add(new(taskbar, taskbarName, taskbarAbout, G.Screen, status, setTaskbar, () =>
        {
            if (s.AddonsOn.Contains(taskbar.Id)) TaskbarLines(taskbar, status, filter);
            else
            {
                NoSettings(taskbar, G.Screen, Tr("켜면 이 애드온의 설정이 여기에 보입니다", "Turn on this add-on to see its settings here"), filter);
                Behind(Tr("작업표시줄 애드온을 켜야 합니다", "Turn on the taskbar add-on first"), () => Go(AddonPageKey(taskbar.Id)), filter, () => TaskbarLines(taskbar, status, filter));
            }
        }));
        foreach (var addon in listed)
        {
            string name = ListedName(addon);
            string about = AddonCatalog.Find(addon.Id)?.About(Lang.Code) ?? "";
            Action<bool, Switch> set = (v, sw) => SetAddon(addon, v, sw);
            var st = AddonLine(s, addon, name, about, G.Plug, set, filter);
            views.Add(new(addon, name, about, G.Plug, st, set, null));
        }
        foreach (var addon in users)
        {
            string name = UserName(addon);
            string about = Tr("직접 넣은 애드온", "Custom add-on");
            Action<bool, Switch> set = (v, sw) => SetAddon(addon, v, sw);
            var st = AddonLine(s, addon, name, about, G.Plug, set, filter);
            views.Add(new(addon, name, about, G.Plug, st, set, null));
        }
        OwnAddons(filter);
        foreach (var v in views) AddonPage(s, v, filter);
        if (collected is null && addonStatuses.Begin(views.Select(v => v.Addon), AddonHub.Offered) is { } read)
            _ = read.ContinueWith(done => Follow(() => addonStatuses.Apply(done), true), TaskScheduler.Default);
    }

    /// 애드온 or one of its sub-pages is the open category.
    private static bool OnAddonPages => current == "addons" || current.StartsWith("addon:", StringComparison.Ordinal);

    /// An add-on's name: the catalog's, which has Bloom's languages and is here before the add-on's addon.json; that
    /// file's for one the user put in.
    private static string ListedName(Addon addon) => AddonCatalog.Find(addon.Id)?.Title(Lang.Code) ?? UserName(addon);

    private static string UserName(Addon addon) => addon.Manifest?.Title(Lang.Code) ?? addon.Id;

    /// 애드온 목록's button while this window is open: null before it ran, "" while it runs, else what it found.
    private string? addonCheck;

    internal void AddonFoundForQa(string? found) => addonCheck = found;

    /// While the button runs: it downloads (업데이트) rather than reads (업데이트 확인).
    private bool addonUpdating;

    /// One add-on as the button reports it: its version before and after, a newer one it has to download, and whether its
    /// read or its download failed.
    internal sealed record AddonChecked(string Name, string? Before, string? After, string? Offered, bool Failed);

    /// An add-on here (downloaded, or broken) whose latest release as last read is newer: what 업데이트 downloads. One
    /// never downloaded has its own 받기 (its switch needs its addon.json's license first).
    private static bool IsNewer(Addon a) => !a.User && !a.Fetch.Busy && (a.Manifest is not null || a.Broken) && a.Offer() is not null;

    /// The button: 업데이트 (n) while n add-ons have a newer version, else 업데이트 확인; what it does while it runs.
    internal static string AddonCheckLabel(bool running, bool updating, int newer) =>
        running ? updating ? Tr("업데이트하는 중…", "Updating…") : Tr("확인하는 중…", "Checking…")
        : newer > 0 ? Tr($"업데이트 ({newer})", $"Update ({newer})") : Tr("업데이트 확인", "Check for Updates");

    /// The button's click. With no newer version known, every add-on reads its latest release now (AddonHub.LookNow) and
    /// the button counts what it found; with some, it downloads and puts in all of them (AddonHub.Update, at once while
    /// one is on). Once all have ended, the line under 애드온 목록 says what changed; each add-on's own line shows how far
    /// its download is.
    private async void CheckAddons(IReadOnlyList<AddonView> views)
    {
        if (addonCheck == "") return;
        var newer = views.Select(v => v.Addon).Where(IsNewer).ToList();
        var before = views.Select(v => v.Addon.Manifest?.Version).ToList();
        addonCheck = "";
        addonUpdating = newer.Count > 0;
        Build(lastFilter);
        bool[] failed;
        if (addonUpdating)
        {
            await Task.WhenAll(newer.Select(AddonHub.Update));
            failed = views.Select(v => newer.Contains(v.Addon) && v.Addon.Fetch.Failed is not null).ToArray();
        }
        else
            failed = (await AddonHub.LookNow(views.Select(v => v.Addon))).Select(read => !read).ToArray();
        addonCheck = AddonCheckText(views.Select((v, i) => new AddonChecked(v.Name, before[i], v.Addon.Manifest?.Version,
            IsNewer(v.Addon) ? v.Addon.Offer()?.Version : null, failed[i])).ToList(), addonUpdating);
        Follow(() => true, true); // the page may be in use by now: not under a field being typed in or the mouse held
    }

    /// What the button found, each with its add-ons on the line under it: the ones now on a newer version; the ones whose
    /// download (after 업데이트, `updated`) or read (after 업데이트 확인) failed; the ones with a newer version to download;
    /// else that all are up to date.
    internal static string AddonCheckText(IReadOnlyList<AddonChecked> list, bool updated)
    {
        var lines = new List<string>();
        void Say(string what, IEnumerable<string> which)
        {
            string names = string.Join(", ", which);
            if (names.Length > 0) lines.AddRange([what, names]);
        }
        Say(Tr("새 버전으로 업데이트했습니다", "Updated to a new version"), list.Where(a => a.After is { } v && a.Before != v).Select(a => $"{a.Name} {a.After}"));
        Say(updated ? Tr("새 버전을 받지 못했습니다", "Could not download the new version") : Tr("새 버전을 확인하지 못했습니다", "Could not check for a new version"), list.Where(a => a.Failed).Select(a => a.Name));
        Say(Tr("새 버전이 있습니다", "A new version is available"), list.Where(a => !a.Failed && a.Offered is not null).Select(a => $"{a.Name} {a.Offered}"));
        return lines.Count > 0 ? string.Join("\n", lines) : Tr("모두 최신 버전입니다", "All add-ons are up to date");
    }

    /// Under the list: where the add-ons of one's own go.
    private void OwnAddons(string filter)
    {
        if (collected is not null || filter.Length > 0 || current != "addons") return;
        var words = Theme.T(Tr("user-addons 폴더에 넣은 애드온은 Bloom을 다시 시작하면 보입니다", "Add-ons placed in the user-addons folder appear after restarting Bloom"), AboutSize, Theme.P.TextOnFrame);
        stack.Children.Add(HeadLine(words, null, (Tr("폴더 열기", "Open folder"), () =>
        {
            System.IO.Directory.CreateDirectory(AddonStore.UserDir); // there only once somebody wants to put one in
            Launch.Open(AddonStore.UserDir);
        }
        ), CardGap));
    }

    /// An add-on's page, under 애드온 in the list: a card with its switch, then its settings (`Body`) or that it has none,
    /// and at the end which version is here.
    private void AddonPage(Settings s, AddonView v, string filter)
    {
        string key = AddonPageKey(v.Addon.Id);
        if (!Page(key, v.Name, v.Glyph, v.About, filter, "addons", v.Status.State == AddonState.Running ? Theme.P.Ok : null)) return;
        bool open = collected is null && filter.Length == 0 && key == current;
        if (open) AddonHead(s, v, filter);
        // The groups must exist for a direct link even before the host answers. Only this page needs its schema.
        if (v.Body is { } body) body();
        else if (HasSettings(v.Addon)) AddonSettings(v.Addon, filter);
        else NoSettings(v.Addon, v.Glyph, Tr("이 애드온에는 설정이 없습니다", "This add-on has no settings"), filter);
        if (open) AddonVersion(v.Addon, v.Name, filter);
    }

    /// The first card of an add-on's page: its mark, its name over how it is, and its control, as a feature's switch heads
    /// the card of its lines. Under it what helps after it stopped.
    private void AddonHead(Settings s, AddonView v, string filter)
    {
        var control = AddonControl(s, v.Addon, v.Name, v.Status, v.Set);
        Header("");
        Place(v.Name, null, () =>
        {
            var r = Blank(AddonPictures.SeatSize + 16);
            var seat = AddonPictures.Seat(v.Addon.Id, v.Glyph, !ToGet(v.Addon) && s.AddonsOn.Contains(v.Addon.Id));
            seat.Margin = new Thickness(0, 0, 14, 0);
            r.Add(seat, GridLength.Auto);
            r.Add(AddonWords(Theme.T(v.Name, TitleSize, Theme.P.Text, Theme.Semi), "", v.Addon, v.Status), new GridLength(1, GridUnitType.Star));
            control.Control.Margin = new Thickness(16, 0, 0, 0);
            r.Add(control.Control, GridLength.Auto);
            return r;
        }, control.Press, d => Turn(control, d > 0), filter);
        AddonRescue(v.Addon, v.Status, filter);
    }

    /// The last card of an add-on's page: the version that is here, its license and its source.
    private void AddonVersion(Addon addon, string name, string filter)
    {
        if (addon.Manifest is not { } m) return;
        string product = m.Title(Lang.Code), license = m.License.Length > 0 ? Tr($"{m.License} 라이선스", $"{m.License} license") : "";
        Action? source = m.Source.Length > 0 ? () => AddonConsent.OpenSource(addon) : null;
        Header("");
        Add(Tr($"버전 {m.Version}", $"Version {m.Version}"), string.Join(", ", new[] { product == name ? "" : product, license }.Where(w => w.Length > 0)),
            source is null ? null : RowButton(Tr("소스 보기", "View Source"), source), source, null, filter);
    }

    /// Where an open add-on's settings would be: that it has none (`words`), or that they come with the add-on.
    private void NoSettings(Addon addon, char glyph, string words, string filter)
    {
        if (collected is not null || filter.Length > 0 || pageKey != current) return;
        if (ToGet(addon)) words = Tr("애드온을 받으면 설정이 여기에 보입니다", "Download this add-on to see its settings here");
        stack.Children.Add(new EmptyState(new EmptyWords(glyph, words), _ => { }) { Margin = new Thickness(Side, 48, Side, 24) });
    }

    /// An add-on's words: its name, what it does, and AddonSays. A host's own line about why it refused or failed stands
    /// under that as it wrote it (in English).
    private static StackPanel AddonWords(TextBlock name, string about, Addon addon, AddonStatus status)
    {
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Children = { name } };
        void Under(string? text, double size, System.Windows.Media.Brush ink, double gap)
        {
            if (text is not { Length: > 0 }) return;
            var t = Theme.T(Hangul.KeepAll(text), size, ink);
            t.TextWrapping = TextWrapping.Wrap;
            t.Margin = new Thickness(0, gap, 0, 0);
            t.MaxHeight = Math.Ceiling(t.FontSize * t.FontFamily.LineSpacing * 2) + 1;
            t.ToolTip = text.Length > 40 ? text : null;
            words.Children.Add(t);
        }
        var (state, next) = AddonSays(addon, status);
        Under(about, AboutSize, Theme.P.TextFaint, AboutGap);
        Under(state, AboutSize, status.State == AddonState.Running && !addon.Fetch.Busy ? Theme.P.Ok : Theme.P.TextDim, about.Length > 0 ? 4 : AboutGap);
        Under(next, MarkSize, Theme.P.TextFaint, AboutGap);
        Under(status.HostMessage, MarkSize, Theme.P.TextFaint, AboutGap);
        return words;
    }

    /// An add-on's line on 애드온: the picture of what it does at the start (AddonArt; its glyph large where Bloom has no
    /// picture of it), then its words, and at the end its control with the › to its page.
    private static Row AddonRow(Addon addon, string title, string about, char glyph, AddonStatus status, FrameworkElement end)
    {
        var r = Blank(100);
        r.Padding = new Thickness(0, 6, EndPad, 6);

        // the picture moves while the line is on screen (AddonArt)
        FrameworkElement inner;
        if (AddonArt.For(addon.Id) is { } art)
        {
            inner = art;
            r.MouseEnter += (_, _) => art.Pointed = true;
            r.MouseLeave += (_, _) => art.Pointed = false;
        }
        else
        {
            var big = Theme.Glyph(glyph, 30, Theme.P.TextFaint);
            big.Opacity = 0.6;
            big.HorizontalAlignment = HorizontalAlignment.Center;
            big.VerticalAlignment = VerticalAlignment.Center;
            inner = big;
        }
        var panel = new SmoothBorder { Width = 232, Height = 84, CornerRadius = Radii.Raised, Background = Theme.P.Raised, Child = inner };
        panel.Margin = new Thickness(6 - WordPad, 0, 16, 0); // the picture nearer the card's edge than a line's words
        r.Add(panel, GridLength.Auto);

        var words = AddonWords(Theme.T(title, TitleSize, Theme.P.Text), about, addon, status);
        r.Add(words, new GridLength(1, GridUnitType.Star));
        double pictured = panel.Width + panel.Margin.Left + panel.Margin.Right;
        r.SizeChanged += (_, e) =>
        {
            // the picture gives its room to the words where they would have too little
            if (!e.WidthChanged) return;
            bool shown = panel.Visibility == Visibility.Visible;
            panel.Visibility = words.ActualWidth - (shown ? 0 : pictured) >= WordsLeast ? Visibility.Visible : Visibility.Collapsed;
        };

        end.Margin = new Thickness(16, 0, 0, 0);
        r.Add(end, GridLength.Auto);
        return r;
    }

    /// An add-on's one control: 받기 until it is here, how far a download is, else its switch. `Press`: what it does (null:
    /// nothing now).
    private (FrameworkElement Control, Action? Press) AddonControl(Settings s, Addon addon, string name, AddonStatus status, Action<bool, Switch> set)
    {
        if (addon.Fetch.Busy) return (AddonComing(addon.Fetch), null);
        if (ToGet(addon)) return AddonGet(addon);
        var sw = AddonSwitch(s, addon, name, status, set, out var toggle);
        return (sw, toggle);
    }

    /// ← and → on an add-on's control: its switch off and on.
    private static bool Turn((FrameworkElement Control, Action? Press) end, bool on)
    {
        if (end is not (Switch sw, { } press) || sw.On == on) return false;
        press();
        return true;
    }

    /// An add-on's switch, greyed where it can't run; a click on it switches it (its line's click opens the page).
    private static Switch AddonSwitch(Settings s, Addon addon, string name, AddonStatus status, Action<bool, Switch> set, out Action? toggle)
    {
        bool usable = status.State is not (AddonState.Dev or AddonState.NotShipped or AddonState.Broken);
        Switch? sw = null;
        sw = Toggle(s.AddonsOn.Contains(addon.Id), v => set(v, sw!), out var flip);
        toggle = usable ? flip : null;
        if (!usable)
        {
            sw.On = false;
            sw.Opacity = 0.45;
            sw.IsHitTestVisible = false;
            return sw;
        }
        sw.Bind(name, flip);
        sw.Cursor = System.Windows.Input.Cursors.Hand;
        sw.MouseLeftButtonUp += (_, e) =>
        {
            flip();
            e.Handled = true;
        };
        return sw;
    }

    /// One add-on's line: how it is under its name, its control (AddonControl) and a › to its page, which the line's click
    /// and Enter open; ←→ turn its switch. Under it what helps after it stopped. Returns the status it showed.
    private AddonStatus AddonLine(Settings s, Addon addon, string title, string about, char glyph, Action<bool, Switch> set, string filter)
    {
        // the status reads the host's state files: not while the launcher's search collects the lines
        if (Record(title, about, filter)) return new AddonStatus(AddonState.Off);
        var status = addonStatuses.Of(addon, AddonHub.Offered);
        (FrameworkElement, Action?) control = default;
        Place(title, about, () =>
        {
            control = AddonControl(s, addon, title, status, set);
            var chevron = Theme.Glyph(G.Right, 10, Theme.P.TextFaint);
            chevron.Margin = new Thickness(14, 0, 0, 0);
            chevron.VerticalAlignment = VerticalAlignment.Center;
            var end = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center, Children = { control.Item1, chevron } };
            // on the page, a line with its picture; a match while filtering, a plain one
            return filter.Length == 0 ? AddonRow(addon, title, about, glyph, status, end) : Line(title, about, end);
        }, () => Go(AddonPageKey(addon.Id)), d => Turn(control, d > 0), filter);
        AddonRescue(addon, status, filter);
        return status;
    }

    /// Under an add-on that stopped or could not start: a line to start it again, and one to report it.
    private void AddonRescue(Addon addon, AddonStatus status, string filter)
    {
        if (status.State is AddonState.SafeMode or AddonState.Download or AddonState.PdbMissing or AddonState.PortCrashed
            or AddonState.Restart or AddonState.Standalone or AddonState.Stopped)
        {
            bool reset = status.State == AddonState.SafeMode;
            string again = reset ? Tr("다시 켜기", "Turn On Again") : Tr("다시 시도", "Retry");
            void Again()
            {
                _ = AddonHub.Retry(addon, reset);
                Build(lastFilter);
            }
            Add(again, reset ? Tr("탐색기가 멈춘 기록을 지우고 다시 켭니다", "Clears the Explorer crash record and turns the add-on back on") : Tr("이 애드온을 다시 시작합니다", "Restart this add-on"),
                RowButton(again, Again), Again, null, filter);
        }
        AddonReport(addon, status, filter);
    }

    /// What an add-on's line and the head of its page say about it: how it is or how far its download is, and what to do
    /// about that or what comes next (null: nothing). "" where its switch says it all.
    private static (string State, string? Next) AddonSays(Addon addon, AddonStatus status)
    {
        var fetch = addon.Fetch;
        if (fetch.Busy)
            return (fetch.Total > 0 ? Tr("받는 중", "Downloading") : fetch.Done > 0 ? Tr($"{Engine.Size(fetch.Done)} 받음", $"{Engine.Size(fetch.Done)} downloaded")
                : Tr("확인하는 중…", "Checking…"), null);
        if (ToGet(addon))
            return fetch.Failed is { } why ? (Tr("받지 못했습니다", "Could not download it"), FailureText(why))
                : (addon.Offer() is { } first ? Tr($"받을 크기 {Engine.Size(first.Size)}", $"{Engine.Size(first.Size)} to download") : Tr("아직 받지 않았습니다", "Not downloaded yet"), null);
        var (state, next) = AddonStatusText(status);
        if (status.State == AddonState.Off) state = "";
        // a newer version comes from 애드온 목록's 업데이트 (n), also after it failed; a failed look while the version here is
        // the latest is said nowhere, it is tried again tomorrow
        return (state, fetch.Failed is { } failed && addon.Offer() is not null ? $"{Tr("새 버전을 받지 못했습니다", "Could not download the new version")}. {FailureText(failed)}" : next);
    }

    /// How an add-on is, and what to do about it or what comes next (null: nothing).
    internal static (string State, string? Next) AddonStatusText(AddonStatus st) => st.State switch
    {
        AddonState.Checking => (Tr("확인하는 중…", "Checking…"), null),
        AddonState.Dev => (Tr("개발 복사본에서는 켜지 않습니다", "Disabled in development builds"), null),
        AddonState.NotShipped => (Tr("아직 받지 않았습니다", "Not downloaded yet"), null),
        AddonState.Broken => (Tr("애드온 파일이 올바르지 않거나 더 새 Bloom이 필요합니다", "The add-on file is invalid or requires a newer version of Bloom"), null),
        AddonState.Off => (Tr("꺼짐", "Off"), null),
        AddonState.Skipped => (Tr("Shift를 누른 채 시작해 이번에는 켜지 않았습니다", "Skipped for this session because Bloom started with Shift held down"), null),
        AddonState.Starting when st.Percent >= 0 => (Tr($"기호 파일 받는 중 {st.Percent}%", $"Downloading symbol files {st.Percent}%"), null),
        AddonState.Starting => (Tr("켜는 중", "Starting"), null),
        AddonState.Running when st.Note == RunningNote.Degraded => (Tr("일부 기능만 작동 중입니다", "Partially running"),
            Tr("이 Windows 버전에서 나머지 기능에 필요한 기호를 찾지 못했습니다", "Could not find symbols required for the remaining features on this Windows version")),
        AddonState.Running when st.Note == RunningNote.StandIn => (Tr("대체 작업표시줄로 실행 중입니다", "Running with a substitute taskbar"),
            Tr("이 PC에서는 Windows 작업표시줄을 바꿀 수 없어 Bloom 자체 작업표시줄을 보여 줍니다. 재생 중인 곡과 끌어서 고정하기는 쓸 수 없습니다",
                "The Windows taskbar cannot be changed on this PC, so Bloom shows its own. Now playing and drag to pin are not available")),
        AddonState.Running when st.Note != RunningNote.None => (Tr("빌린 기호로 작동 중입니다", "Running with fallback symbols"),
            Tr("Microsoft가 이번 Windows 업데이트의 기호 파일을 올릴 때까지 이전 빌드의 기호를 씁니다", "Using symbols from an earlier build until Microsoft publishes symbols for this Windows update")),
        AddonState.Running => (Tr("작동 중", "Running"), null),
        // a host that tells the 404 apart says for certain that they are not there yet
        AddonState.PdbMissing => (Tr("기호 파일을 기다리는 중입니다", "Waiting for symbol files"),
            Tr($"Microsoft가 이번 Windows 업데이트의 기호 파일을 아직 올리지 않았습니다. {RetryMinutes}분마다 다시 시도합니다",
                $"Microsoft has not published symbols for this Windows update yet. Retrying every {RetryMinutes} min")),
        AddonState.PortCrashed => (Tr("빌린 기호로 작동하던 중 탐색기가 멈춰 이 애드온을 껐습니다", "Turned off because Explorer crashed while using fallback symbols"),
            Tr("Microsoft가 기호 파일을 올리면 다시 켜집니다", "It turns back on once Microsoft publishes the symbol files")),
        AddonState.SafeMode => (Tr("탐색기가 연달아 멈춰 이 애드온을 껐습니다", "Turned off because Explorer crashed repeatedly"), null),
        AddonState.NoSymbols => (Tr("이 Windows 버전에는 필요한 기호가 없습니다", "Required symbols are not available for this Windows version"), null),
        AddonState.Windhawk => (Tr("Windhawk에서 같은 모드가 켜져 있습니다", "The matching mod is on in Windhawk"),
            Tr("Windhawk에서 해당 모드를 끄세요. Windhawk를 쓰지 않으면 서비스를 수동 시작으로 바꾸고 종료하거나 삭제하세요",
                "Turn it off in Windhawk. If you don't use Windhawk, set its service to manual startup and close or uninstall it")),
        AddonState.Blocked => (Tr("Windows 보안(스마트 앱 컨트롤)이 불러오기를 막았습니다", "Windows Security (Smart App Control) blocked loading"), null),
        AddonState.Download => (Tr("기호 파일을 받지 못했습니다", "Could not download symbol files"), SymbolsNext(st.PortingHost)),
        AddonState.Restart => (Tr("탐색기를 다시 시작해야 합니다", "Explorer restart required"), Tr("탐색기를 다시 시작한 뒤 다시 시도하세요", "Restart Explorer and try again")),
        AddonState.Standalone => (Tr("따로 설치한 같은 프로그램이 이미 실행 중입니다", "The same program, installed separately, is already running"),
            Tr("그 프로그램을 닫고 다시 시도하세요", "Close it and try again")),
        // a service host that failed says how in its own words, which stand under this (AddonWords)
        AddonState.Stopped when st.HostMessage is not null => (Tr("오류로 멈췄습니다", "Stopped after an error"), null),
        _ => (Tr("이 애드온이 멈췄습니다", "This add-on stopped unexpectedly"), null),
    };

    private static int RetryMinutes => (int)AddonRunner.DownloadRetry.TotalMinutes;

    /// From a host before porting, a download of symbol files that failed is most often Microsoft not having published a new
    /// Windows build's yet, so it says so and that Bloom tries again by itself. A porting host reports that case as
    /// PdbMissing, so its Download is the connection or this PC.
    private static string SymbolsNext(bool portingHost) => portingHost
        ? Tr($"인터넷 연결을 확인하세요. {RetryMinutes}분마다 다시 시도합니다", $"Check your internet connection. Retrying every {RetryMinutes} min")
        : Tr($"인터넷 연결이 정상이면 Microsoft가 이번 Windows 업데이트의 기호 파일을 아직 올리지 않은 것일 수 있습니다. {RetryMinutes}분마다 다시 시도합니다",
            $"If your connection works, Microsoft may not have published symbols for this Windows update yet. Retrying every {RetryMinutes} min");

    /// The switch: the first time on, AddonConsent asks (once per add-on) what Settings has always asked; then the
    /// setting is saved and the host started or stopped.
    private void SetAddon(Addon addon, bool on, Switch sw)
    {
        if (on && !AddonConsent.Confirmed(addon) && !AddonConsent.Ask(Window.GetWindow(this), addon))
        {
            sw.On = false;
            return;
        }
        _ = AddonHub.Set(addon, on);
        addonStatuses.Invalidate(clear: true);
        Build(lastFilter);
    }
}
