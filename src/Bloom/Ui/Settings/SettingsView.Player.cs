using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using Bloom.App;
using Bloom.Core;
using Bloom.Music;
using Bloom.Search;

namespace Bloom.Ui;

/// 설정 > 도구 > 미니 플레이어: how it plays (직접 · JRiver · foobar2000 · MusicBee) and what the picked way needs —
/// JRiver's address, user and password (the password encrypted for this Windows user, like the API keys; its lines stay
/// while any JRiver value is saved, so it can be cleared), the programs' paths.
internal sealed partial class SettingsView
{
    private void PlayerGroup(Settings s, string filter)
    {
        Header(Tr("미니 플레이어", "Mini Player"), own: true);
        FeatureGate(filter, "player", about: Hover(Tr("파일 검색 결과의 오디오 파일에서 Ctrl+K › ‘미니 플레이어로 재생’을 고릅니다. 음악 파일은 읽기만 합니다.", "Press Ctrl+K › ‘Play in Mini Player’ on an audio file in search results. Audio files are only read, never modified.")));
        string way = PlayerWays.Of(s.PlayerMode);
        Choice(Tr("재생 방식", "Playback method"), Hover(way switch
        {
            PlayerWays.Jriver => Tr("JRiver Media Center의 웹 서비스(MCWS)로 틀고 조작합니다. 대기열은 JRiver의 것입니다.", "Plays and controls music via JRiver Media Center's web service (MCWS). Uses JRiver's queue."),
            PlayerWays.Foobar => Tr("명령줄로 틀고, Windows 미디어 세션으로 지금 곡을 읽고 조작합니다. 곡을 틀면 foobar2000이 파일을 여는 방식을 따릅니다.", "Starts playback via command line and reads/controls the current track via Windows Media Session. Follows foobar2000's file-opening behavior."),
            PlayerWays.MusicBee => Tr("명령줄로 틀고 조작합니다. 지금 곡은 창 제목으로 읽습니다.", "Plays and controls via command line. Reads the current track from the window title."),
            _ => Tr("Bloom이 직접 재생합니다. flac, mp3, wav, m4a, aac, wma 파일을 엽니다.", "Played directly by Bloom. Supports flac, mp3, wav, m4a, aac, and wma files."),
        }), PlayerWays.All.Select(w => (w.key, w.name)).ToArray(), way, v =>
        {
            s.PlayerMode = v;
            MusicPlayer.ModeChanged();
            RebuildSoon(); // the lines of the picked way
        }, filter);

        // JRiver's lines: while it is the way, or while a JRiver value is saved (its password can be cleared here)
        bool password = collected is null && ApiKeys.Has(MusicPlayer.JriverKey);
        if (way == PlayerWays.Jriver || s.JriverAddress.Length > 0 || s.JriverUser.Length > 0 || password)
        {
            string address = string.IsNullOrWhiteSpace(s.JriverAddress) ? Mcws.DefaultAddress : s.JriverAddress;
            // plain http to another PC (a LAN setup is allowed): the password goes unencrypted, said on the rows it concerns
            string clear = Mcws.PasswordInClear(s.JriverAddress) ? ", " + Tr("주의: http라서 비밀번호가 암호화되지 않은 채 네트워크로 전송됩니다. https 주소를 권장합니다", "Warning: Over http, your password is sent unencrypted across the network. An https URL is recommended") : "";
            var (addressAt, userAt) = (Here(Tr("JRiver 주소", "JRiver URL")), Here(Tr("JRiver 사용자", "JRiver username")));
            Add(addressAt.Line, Hover(Tr($"{address}, JRiver의 Media Network(웹 서비스)가 켜져 있어야 합니다. 클릭해서 바꾸기", $"{address}, JRiver's Media Network (web service) must be enabled. Click to change") + clear, address + clear), null, () => EditJriver("address", addressAt), null, filter);
            Add(userAt.Line, s.JriverUser.Length == 0 ? Hover(Tr("없음, JRiver에 사용자 이름과 비밀번호를 정했을 때만 필요합니다. 클릭해서 입력", "None, only needed if a username and password are set in JRiver. Click to enter"), Tr("없음", "None")) : Hover(Tr($"{s.JriverUser}, 클릭해서 바꾸기", $"{s.JriverUser}, click to change"), s.JriverUser), null, () => EditJriver("user", userAt), null, filter);
            LineWords passwordState = collected is not null ? "" : password ? Hover(Tr("저장됨, 이 PC에만 암호화하며 JRiver 요청에만 씁니다. 클릭해서 바꾸기", "Saved, encrypted on this PC only and used only for JRiver requests. Click to change") + clear, Tr("저장됨", "Saved") + clear)
                : Hover(Tr("없음, 클릭해서 입력", "None, click to enter"), Tr("없음", "None"));
            Add(Tr("JRiver 비밀번호", "JRiver Password"), passwordState, null, () => EditJriver("password"), null, filter);
        }
        if (way == PlayerWays.Foobar) ProgramRow(PlayerWays.Foobar, "foobar2000", s.FoobarPath, filter);
        if (way == PlayerWays.MusicBee) ProgramRow(PlayerWays.MusicBee, "MusicBee", s.MusicBeePath, filter);
        EndGate(); // file search has its 음악 without the mini player too
        SmallMusicRow(s, filter);
    }

    private void SmallMusicRow(Settings s, string filter)
    {
        var inv = CultureInfo.InvariantCulture;
        Choice(Tr("작은 음악 파일 숨기기", "Hide Small Music Files"), Hover(Tr("음악 종류로 찾을 때 이 크기보다 작은 파일은 빼고 보여 줍니다", "Leaves out files smaller than this when you search by Music")),
            SmallMusic.Sizes.Select(mb => (mb.ToString(inv), mb == SmallMusic.Off ? Tr("끄기", "Off") : $"{mb} MB")).ToArray(), SmallMusic.Of(s.MusicLeastMb).ToString(inv), v =>
            {
                s.MusicLeastMb = int.Parse(v, inv);
                host.Window.Refresh(true);
            }, filter);
    }

    private void ProgramRow(string way, string name, string path, string filter)
    {
        var (ready, found) = path.Length > 0 ? (true, null) : Found("player|" + way, path, setting => MusicPlayer.FindExe(way, setting));
        LineWords sub = path.Length > 0 ? Hover(Tr($"{path}, 클릭해서 바꾸기", $"{path}, click to change"), path)
            : !ready ? PcWords.Checking
            : found is { Length: > 0 } ? Hover(Tr($"자동으로 찾음 ({found}). 다른 곳에 있으면 클릭해 경로를 입력하세요", $"Auto-detected ({found}). Click to enter path if installed elsewhere"), found)
            : Tr("찾지 못했습니다. 클릭해 .exe 경로를 입력하세요", "Not found. Click to enter .exe path");
        string title = Tr($"{name} 프로그램", $"{name} program");
        var at = Here(title);
        Add(title, sub, null, () =>
        {
            string? v = ValueWindow.Ask(Window.GetWindow(this), Tr($"{name} 프로그램 경로", $"{name} executable path"), Tr($"{name}.exe의 전체 경로입니다. 비워 두면 Bloom이 실행 중인 것이나 보통의 설치 폴더에서 찾습니다.", $"Full path to {name}.exe. If left blank, Bloom looks for a running instance or checks standard install folders."), path, false, path.Length > 0, p => p.Length == 0 || (Path.IsPathFullyQualified(p.Trim('"')) && File.Exists(p.Trim('"')) && p.Trim('"').EndsWith(".exe", System.StringComparison.OrdinalIgnoreCase)) ? null : Tr("있는 .exe 파일의 전체 경로여야 합니다", "Must be the full path to an existing .exe file"));
            if (v is null) return;
            History.Change(at, () =>
            {
                if (way == PlayerWays.Foobar) Settings.Current.FoobarPath = v.Trim('"');
                else Settings.Current.MusicBeePath = v.Trim('"');
            });
            Settings.Save();
            Build(lastFilter);
        }, null, filter);
    }

    /// JRiver's address, user or password, typed in a ValueWindow; the player drops what it knew of JRiver.
    private void EditJriver(string what, SettingsHistory.Place? at = null)
    {
        var s = Settings.Current;
        var (address, user) = (s.JriverAddress, s.JriverUser);
        var owner = Window.GetWindow(this);
        switch (what)
        {
            case "address":
                {
                    string? v = ValueWindow.Ask(owner, Tr("JRiver 주소", "JRiver URL"), Tr($"JRiver가 실행되는 PC의 주소입니다 (기본 {Mcws.DefaultAddress}). JRiver의 Media Network를 켜야 웹 서비스(MCWS)가 열립니다.", $"Address of the PC running JRiver (default: {Mcws.DefaultAddress}). Enable Media Network in JRiver to turn on the web service (MCWS)."), s.JriverAddress, false, s.JriverAddress.Length > 0,
                        a => a.Length == 0 || Mcws.Base(a) is not null ? null : Tr("http://주소:포트 형식으로 적으세요", "Enter in http://host:port format"));
                    if (v is null) return;
                    address = v;
                    break;
                }
            case "user":
                {
                    string? v = ValueWindow.Ask(owner, Tr("JRiver 사용자", "JRiver username"), Tr("JRiver에 사용자 이름과 비밀번호를 정했을 때만 적습니다. 없으면 비워 두세요.", "Only enter if a username and password are set in JRiver. Otherwise, leave blank."), s.JriverUser, false, s.JriverUser.Length > 0);
                    if (v is null) return;
                    user = v;
                    break;
                }
            default:
                {
                    string? v = ValueWindow.Ask(owner, Tr("JRiver 비밀번호", "JRiver Password"), Tr("이 PC에만 암호화하여 저장하며 JRiver에 보내는 요청에만 사용합니다. 입력하는 동안 보이지 않습니다.", "Encrypted on this PC only and used solely for requests to JRiver. Hidden while typing."), "", true, ApiKeys.Has(MusicPlayer.JriverKey));
                    if (v is null) return;
                    _ = StoreJriverPassword(v);
                    return;
                }
        }
        void Set((string address, string user) to)
        {
            (s.JriverAddress, s.JriverUser) = to;
            Settings.Save();
            MusicPlayer.JriverChanged();
        }
        var was = (s.JriverAddress, s.JriverUser);
        History.Change(at!, () => Set((address, user)), () => Set(was));
        Build(lastFilter);
    }

    private async Task StoreJriverPassword(string password)
    {
        if (password.Length == 0) await ApiKeys.RemoveAsync(MusicPlayer.JriverKey);
        else await ApiKeys.SetAsync(MusicPlayer.JriverKey, password); // DPAPI and the file off the UI thread
        MusicPlayer.JriverChanged();
        Build(lastFilter);
    }
}
