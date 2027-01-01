using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Bloom.Core;
using Bloom.Native;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// 시스템: switches that act at once (dark mode, mute, Bluetooth …), each showing where it stands now.
/// They are found by name in the root search too ("다크", "mute", "볼륨 30").
internal sealed partial class Engine
{
    private sealed record SysToggle(string Id, string Ko, string En, char Glyph, string Words)
    {
        public MatchTarget Match { get; } = MatchTarget.Named(Ko, En, Words);
    }

    private static readonly SysToggle[] Toggles =
    {
        new("sys:dark", "다크 모드", "Dark Mode", '', "dark mode light theme 다크 모드 라이트 테마 어두운 밝은 야간"),
        new("sys:mute", "소리 끄기", "Mute", '', "mute sound speaker audio 음소거 소리 끄기 스피커 무음"),
        new("sys:volume", "볼륨", "Volume", '', "volume sound louder quieter 볼륨 소리 크게 작게 음량"),
        new("sys:mic", "마이크 끄기", "Mute mic", '', "microphone mic mute 마이크 음소거 끄기"),
        new("sys:output", "소리 출력 장치", "Audio Output Device", '', "output device speaker headphones switch audio 출력 장치 스피커 헤드폰 이어폰 바꾸기"),
        new("sys:bluetooth", "블루투스", "Bluetooth", '', "bluetooth bt 블루투스 무선"),
        new("sys:wifi", "Wi-Fi", "Wi-Fi", '', "wifi wi-fi wireless 와이파이 무선 인터넷"),
        new("sys:networks", "네트워크 고르기", "Other networks", '', "wifi wi-fi 와이파이 choose a network"),
        new("sys:devices", "기기 보기", "Paired devices", '', "bluetooth 블루투스 bt view devices"),
        new("sys:hidden", "숨긴 파일 보기", "Show Hidden Files", '', "hidden files explorer show 숨김 숨긴 파일 보기 탐색기"),
        new("sys:ext", "파일 확장자 보기", "Show File Extensions", '', "file extensions explorer show 확장자 보기 탐색기"),
        new("sys:sleep", "절전", "Sleep", '', "sleep suspend 절전 잠자기 수면"),
        new("sys:display", "화면 끄기", "Turn Off Display", '', "display off monitor screen 화면 끄기 모니터 끄기"),
        new("sys:recycle", "휴지통 비우기", "Empty Recycle Bin", G.Delete, "empty recycle bin trash 휴지통 비우기 삭제"),
    };

    private static PcSwitches Pc => PcSwitches.Now;

    private static bool? bluetooth, wifi;
    private static long radiosAt; // when they were read last (0 = not yet)
    private static int radiosBusy;
    private static Task radiosRead = Task.CompletedTask;
    private static int radiosTurned; // what was read of them before one was turned counts no more

    private readonly SlowSwitches slow = new();

    private bool IsDark => slow.Of("sys:dark") ?? SysRead("sys:dark", () => Pc.DarkMode);
    private bool ShowsHiddenFiles => slow.Of("sys:hidden") ?? Pc.HiddenFilesShown;
    private bool ShowsExtensions => slow.Of("sys:ext") ?? Pc.ExtensionsShown;
    private bool? RadioOn(string id) => slow.Of(id) ?? (id == "sys:bluetooth" ? bluetooth : wifi);

    /// The sound and dark-mode states as read last, for SysReadMs: their rows are built on the UI thread for each letter
    /// that matches them in the root search, and each sound read opens the audio device anew. A switch reads anew (Done).
    private const int SysReadMs = 1500;
    private static readonly Dictionary<string, (object? value, long at)> sysReads = new();

    private static T SysRead<T>(string id, Func<T> read)
    {
        long now = Environment.TickCount64;
        lock (sysReads)
            if (sysReads.TryGetValue(id, out var last) && now - last.at < SysReadMs) return (T)last.value!;
        T value = read();
        lock (sysReads) sysReads[id] = (value, now);
        return value;
    }

    public List<Section> SystemView(string text)
    {
        RefreshRadios();
        var q = new Query(text);
        if (q.IsEmpty) return SystemBoard();
        var sections = new List<Section>();
        var set = LevelAsk(text, onBoard: true);
        bool sound = set?.Id == "sys:setvolume" || Toggles.Any(t => t.Id == "sys:volume" && Matcher.Score(q, t.Match) >= 560);
        if (sound) sections.Add(SoundSection(PcFor([PcPart.Mixer])));
        if (set is not null) sections.Add(new Section(null) { Items = { set } });
        var s = new Section(Tr("시스템", "System"));
        foreach (var t in Toggles)
        {
            if (sound && t.Id is "sys:volume" or "sys:mute") continue;
            if (Matcher.Score(q, t.Match) < 560) continue;
            if (SysItem(t.Id) is { } item) s.Items.Add(item);
        }
        foreach (var page in SystemItems.All)
            if (HasSwitchState(page.Target) && Matcher.Score(q, page.Match) >= 560) s.Items.Add(FromSys(page));
        if (s.Items.Count > 0) sections.Add(s);
        if (sections.Count == 0)
            sections.Add(new Section(null) { Empty = new(G.Search, Tr("검색 결과 없음", "No results found")) });
        return sections;
    }

    /// The root search: the switches whose name matches, scored like commands.
    internal IEnumerable<ResultItem> RootToggles(Query q)
    {
        foreach (var t in Toggles)
        {
            int sc = Matcher.Score(q, t.Match);
            if (sc < 560 || SysItem(t.Id) is not { } item) continue;
            item.Score = sc + Usage.Boost(t.Id);
            yield return item;
        }
    }

    private const string NightPage = "ms-settings:" + WindowsPage.NightLight;
    private const string QuietPage = "ms-settings:" + WindowsPage.DoNotDisturb;
    private static bool HasSwitchState(string target) => target is NightPage or QuietPage;

    private BackgroundSnapshot<PcValue<bool?>>? night, quiet;

    /// A settings page that also says where its switch stands. Windows can block on the notification manager.
    private string SwitchState(string target)
    {
        bool light = target == NightPage;
        bool? Read() => light ? Pc.NightLightOn : Pc.DoNotDisturbOn;
        if (Pc.AtOnce) return State(Read());
        ref var snapshot = ref (light ? ref night : ref quiet);
        if (snapshot is null)
        {
            snapshot = new(default, () => new(Read()), SysReadMs, target);
            snapshot.Updated += () => host.Window?.Dispatcher.BeginInvoke(host.Window.DataChanged);
        }
        var known = snapshot.Read();
        return known.IsRead ? State(known.Value) : PcWords.Checking;

        static string State(bool? on) => on is { } yes ? PcWords.Stands(yes) : Tr("알 수 없음", "Unknown");
    }

    // "볼륨 30", "소리 30%", "brightness 40"
    [GeneratedRegex(@"^\s*(?:(?<screen>밝기|brightness)|볼륨|소리|음량|volume|vol)\s*(\d{1,3})\s*%?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex LevelLine();

    private static string CurrentVolume(int? level) => level is { } now ? Tr($"지금 {now}%", $"Now {now}%") : Tr("출력 장치 없음", "No output device");

    private ResultItem? LevelAsk(string text, bool onBoard = false)
    {
        var m = LevelLine().Match(text);
        if (!m.Success || !int.TryParse(m.Groups[1].Value, out int v) || v > 100) return null;
        if (m.Groups["screen"].Success)
        {
            string title = $"{PcPart.Brightness.Name} {v}%";
            return new ResultItem
            {
                Id = "sys:setbrightness",
                Kind = ItemKind.Toggle,
                Title = title,
                Subtitle = Tr("주 모니터", "Primary monitor"),
                Icon = IconSpec.Of(PcPart.Brightness.Glyph),
                PrimaryLabel = Tr("바꾸기", "Change"),
                StayOpen = true,
                Run = () => PcState.Now.SetPrimaryBrightness(v, done => host.Window.ShowToast(done ? title : SwitchFailed)),
            };
        }
        var state = onBoard ? PcFor([PcPart.Mixer]) : null;
        return new ResultItem
        {
            Id = "sys:setvolume",
            Kind = ItemKind.Toggle,
            Title = Tr($"볼륨 {v}%로", $"Set volume to {v}%"),
            Subtitle = CurrentVolume(state?.Output.Value is { } level ? (int)Math.Round(level.Percent) : SysRead("sys:volume", () => Pc.Volume)),
            Icon = IconSpec.Of(''),
            PrimaryLabel = Tr("바꾸기", "Change"),
            Run = state is null ? () => Done(Pc.SetVolume(v), Tr($"볼륨 {v}%", $"Volume {v}%")) : () => state.Set(Knob.Output, v),
        };
    }

    /// An explicit level ("볼륨 30", "밝기 40") as its own section.
    internal Section? RootLevel(string text) => LevelAsk(text) is { } item ? new Section(Tr("시스템", "System")) { Items = { item } } : null;

    private static ResultItem ToggleItem(SysToggle t) => new()
    {
        Id = t.Id,
        Kind = ItemKind.Toggle,
        Title = Tr(t.Ko, t.En),
        Icon = IconSpec.Of(t.Glyph),
        StayOpen = true,
        AsFavorite = new Favorites.Entry { Id = t.Id, Kind = "sys", Title = Tr(t.Ko, t.En) },
    };

    private ResultItem? SysItem(string id)
    {
        var t = Array.Find(Toggles, x => x.Id == id);
        if (t is null) return null;
        var item = ToggleItem(t);
        void Switch(bool? now, Func<bool, bool> set, string onWord, string offWord)
        {
            item.Accessory = now is null ? Tr("없음", "None") : now.Value ? Tr("켜짐", "On") : Tr("꺼짐", "Off");
            item.PrimaryLabel = now == true ? offWord : onWord;
            if (now is null) return;
            item.Run = () =>
            {
                Usage.Touch(id);
                Done(set(!now.Value), Switched(t, !now.Value));
            };
        }
        // one that every open window is told of, and Windows waits for each of them
        void SwitchForAll(bool now, Func<bool, bool> set, string onWord, string offWord)
        {
            Switch(now, set, onWord, offWord);
            item.Run = () => TurnSlowly(t, !now, on => Task.Run(() => set(on)));
        }
        switch (id)
        {
            case "sys:dark":
                item.Subtitle = Tr("Windows 앱과 작업 표시줄의 색", "Color theme for Windows apps and taskbar");
                SwitchForAll(IsDark, Pc.SetDarkMode, Tr("다크로", "Switch to Dark"), Tr("라이트로", "Switch to Light"));
                break;
            case "sys:mute":
                var muted = SysRead(id, () => Pc.Muted(false));
                item.Subtitle = SysRead("sys:volume", () => Pc.Volume) is { } vol ? Tr($"볼륨 {vol}%", $"Volume {vol}%") : null;
                Switch(muted, m => Pc.SetMuted(false, m), Tr("소리 끄기", "Mute"), Tr("소리 켜기", "Unmute"));
                item.Accessory = muted is null ? Tr("없음", "None") : muted.Value ? Tr("음소거", "Muted") : Tr("소리 켜짐", "Unmuted");
                break;
            case "sys:mic":
                var micMuted = SysRead(id, () => Pc.Muted(true));
                item.Subtitle = Tr("기본 마이크", "Default microphone");
                Switch(micMuted, m => Pc.SetMuted(true, m), Tr("마이크 끄기", "Mute mic"), Tr("마이크 켜기", "Unmute mic"));
                item.Accessory = micMuted is null ? Tr("없음", "None") : micMuted.Value ? Tr("음소거", "Muted") : Tr("켜짐", "On");
                break;
            case "sys:volume":
                int? v = SysRead(id, () => Pc.Volume);
                item.Accessory = v is null ? Tr("없음", "None") : $"{v}%";
                item.Subtitle = CurrentVolume(v);
                item.PrimaryLabel = Tr("크게", "Louder");
                if (v is { } cur)
                {
                    item.Run = () => Done(Pc.SetVolume(Math.Min(100, cur + 10)), Tr($"볼륨 {Math.Min(100, cur + 10)}%", $"Volume {Math.Min(100, cur + 10)}%"));
                    item.MoreActions = () => new List<ActionItem>
                    {
                        new() { Title = Tr("10% 작게", "10% lower"), Glyph = '', StayOpen = true, Run = () => Done(Pc.SetVolume(Math.Max(0, cur - 10)), Tr($"볼륨 {Math.Max(0, cur - 10)}%", $"Volume {Math.Max(0, cur - 10)}%")) },
                        new() { Title = Tr("50%로", "Set to 50%"), Glyph = '', StayOpen = true, Run = () => Done(Pc.SetVolume(50), Tr("볼륨 50%", "Volume 50%")) },
                    };
                }
                break;
            case "sys:output":
                var outs = SysRead(id, Pc.Outputs);
                var def = outs.Find(o => o.Default);
                item.Subtitle = def?.Name ?? Tr("출력 장치 없음", "No output device");
                item.Accessory = Tr($"{outs.Count}개", $"{outs.Count}");
                item.PrimaryLabel = Tr("바꾸기", "Change");
                if (outs.Count > 1)
                {
                    // Enter: the next one; Ctrl+K: pick any
                    var next = outs[(outs.IndexOf(def!) + 1) % outs.Count];
                    item.Run = () => Done(Pc.SetDefaultOutput(next.Id), Tr($"출력: {next.Name}", $"Output: {next.Name}"));
                    item.MoreActions = () => outs.Select(o => new ActionItem
                    {
                        Title = o.Name,
                        On = o.Default,
                        Glyph = '',
                        StayOpen = true,
                        Run = () => Done(Pc.SetDefaultOutput(o.Id), Tr($"출력: {o.Name}", $"Output: {o.Name}")),
                    }).ToList();
                }
                break;
            case "sys:networks":
            case "sys:devices":
                item.Kind = ItemKind.Command;
                item.Subtitle = id == "sys:networks" ? PcPart.Wifi.Name : PcPart.Bluetooth.Name;
                item.Run = () => OpenPage(id == "sys:networks" ? SystemPage.Wifi : SystemPage.Bluetooth);
                break;
            case "sys:bluetooth":
            case "sys:wifi":
                RefreshRadios(); // wherever the row is built (the root search, a favorite), not in 시스템 only
                int kind = id == "sys:bluetooth" ? SystemControl.Bluetooth : SystemControl.Wifi;
                bool? on = RadioOn(id);
                item.Subtitle = radiosAt == 0 ? Tr("확인하는 중…", "Checking…") : on is null ? Tr("이 PC에서 사용 불가", "Not available on this PC") : null;
                item.Accessory = on is null ? (radiosAt == 0 ? "…" : Tr("없음", "None")) : on.Value ? Tr("켜짐", "On") : Tr("꺼짐", "Off");
                item.PrimaryLabel = on == true ? Tr("끄기", "Turn off") : Tr("켜기", "Turn On");
                item.MoreActions = () =>
                {
                    var page = SysItem(id == "sys:wifi" ? "sys:networks" : "sys:devices")!;
                    return [new() { Title = page.Title, Glyph = t.Glyph, Run = page.Run! }];
                };
                if (on is not null)
                    item.Run = async () =>
                    {
                        await radiosRead; // a row that just came can still show how the radio was the last time
                        if (RadioOn(id) is { } now) TurnSlowly(t, !now, to => SetRadio(kind, to));
                    };
                break;
            case "sys:hidden":
                item.Subtitle = Tr("탐색기, 열린 창은 F5로 새로고침", "File Explorer, press F5 to refresh open windows");
                SwitchForAll(ShowsHiddenFiles, Pc.SetHiddenFiles, Tr("보이기", "Show"), Tr("숨기기", "Hide"));
                break;
            case "sys:ext":
                item.Subtitle = Tr("탐색기, 열린 창은 F5로 새로고침", "File Explorer, press F5 to refresh open windows");
                SwitchForAll(ShowsExtensions, Pc.SetExtensions, Tr("보이기", "Show"), Tr("숨기기", "Hide"));
                break;
            case "sys:sleep":
                item.Subtitle = Tr("PC를 절전 상태로", "Put PC to sleep");
                item.PrimaryLabel = Tr("절전", "Sleep");
                item.StayOpen = false;
                item.Run = () =>
                {
                    host.SaveAll();
                    _ = System.Threading.Tasks.Task.Delay(400).ContinueWith(_ => Pc.Sleep(), System.Threading.Tasks.TaskScheduler.Default);
                };
                break;
            case "sys:display":
                item.Subtitle = Tr("키나 마우스로 다시 켭니다", "A key or the mouse wakes it");
                item.PrimaryLabel = Tr("끄기", "Turn off");
                item.StayOpen = false;
                item.Run = Pc.DisplayOff;
                break;
            case "sys:recycle":
                // No count on the row: SHQueryRecycleBin walks every item (0.3 s for a few thousand, seconds on a busy PC)
                // and this row is built on the UI thread for nearly any first letter typed in the root search.
                item.Subtitle = Tr("휴지통의 모든 항목 영구 삭제", "Permanently delete all items in the Recycle Bin");
                item.PrimaryLabel = Tr("휴지통 비우기", "Empty Recycle Bin");
                item.Run = () => host.Window.Confirm(Tr("휴지통을 비웁니다", "Empty the Recycle Bin?"),
                    Tr("모든 항목이 영구 삭제됩니다.", "All items will be permanently deleted."), new ActionItem
                    {
                        Title = Tr("휴지통 비우기", "Empty Recycle Bin"),
                        Glyph = G.Delete,
                        Danger = true,
                        StayOpen = true,
                        // a full bin takes seconds to empty: off the UI thread
                        Run = async () => Done(await System.Threading.Tasks.Task.Run(Pc.EmptyRecycleBin), Tr("휴지통 비우기 완료", "Recycle Bin emptied")),
                    });
                break;
        }
        return item;
    }

    /// Turns a switch that takes its time: its rows show it at once, and go back where Windows refuses it.
    private async void TurnSlowly(SysToggle t, bool on, Func<bool, Task<bool>> set)
    {
        Usage.Touch(t.Id);
        if (await slow.Turn(t.Id, on, set, () => host.Window.Refresh(true)) is { } end) Done(end.Done, Switched(t, end.On));
    }

    private static async Task<bool> SetRadio(int kind, bool on)
    {
        bool done = await Pc.SetRadio(kind, on);
        radiosTurned++;
        if (!done) radiosAt = Math.Min(radiosAt, 1); // long ago: it is read again
        else if (kind == SystemControl.Bluetooth) bluetooth = on;
        else wifi = on;
        return done;
    }

    /// After a switch: a toast, and the rows show the new state.
    private void Done(bool ok, string what)
    {
        ForgetReads();
        host.Window.ShowToast(ok ? what : SwitchFailed);
        host.Window.Refresh(true);
    }

    /// What was read is let go: it is from before the switch.
    private static void ForgetReads()
    {
        lock (sysReads) sysReads.Clear();
    }

    private static string SwitchFailed => Tr("설정을 바꾸지 못했습니다. 다시 시도하세요.", "Could not change the setting. Please try again.");

    /// "다크 모드 켬" / "Dark mode on": the switch's name as shown, then where it went.
    private static string Switched(SysToggle t, bool on)
    {
        string name = Tr(t.Ko, t.En);
        return on ? Tr($"{name} 켬", $"{name} turned on") : Tr($"{name} 끔", $"{name} turned off");
    }

    /// The radios answer slowly (WinRT, ~100 ms): read in the background, the list follows when they change.
    private void RefreshRadios()
    {
        if (radiosAt != 0 && Environment.TickCount64 - radiosAt < 3000) return;
        if (System.Threading.Interlocked.Exchange(ref radiosBusy, 1) == 1) return;
        int turned = radiosTurned;
        radiosRead = Task.Run(async () =>
        {
            bool? b = await Pc.Radio(SystemControl.Bluetooth), w = await Pc.Radio(SystemControl.Wifi);
            radiosBusy = 0;
            if (turned != radiosTurned) return;
            bool changed = b != bluetooth || w != wifi || radiosAt == 0;
            bluetooth = b;
            wifi = w;
            radiosAt = Environment.TickCount64;
            if (changed) _ = host.Window.Dispatcher.BeginInvoke(() =>
            {
                // the launcher's own data refresh: it waits while a home block is held; a favorites folder shows the row too
                if (host.Window.Mode is Mode.System or Mode.Root or Mode.Group) host.Window.DataChanged();
            });
        });
    }
}
