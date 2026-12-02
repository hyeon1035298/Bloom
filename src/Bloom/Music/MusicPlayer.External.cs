using System;
using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Threading.Tasks;
using Bloom.Core;

namespace Bloom.Music;

/// Another player (foobar2000, MusicBee, JRiver): its command line or media session, and JRiver's web service (MCWS).
internal static partial class MusicPlayer
{
    // ── another player ──────────────────────────────────────────────────────────────────────────
    /// Sends one request to the player and asks again how it stands a moment later (it needs that long to answer).
    private static async Task Run(PlayerOp op, string? file)
    {
        string way = Way;
        bool ok = way == PlayerWays.Jriver ? await JriverRun(op, file) : await CommandRun(way, op, file);
        if (ok)
        {
            Note = null;
            if (way != PlayerWays.Jriver) Guess(op);
        }
        Changed?.Invoke();
        await Task.Delay(600);
        await Poll();
    }

    /// What a player that does not say whether it plays (MusicBee) is taken to do after a command of ours.
    private static void Guess(PlayerOp op)
    {
        exPlaying = op switch { PlayerOp.Toggle => !exPlaying, PlayerOp.Stop => false, PlayerOp.Add => exPlaying, _ => true };
        exAt = DateTime.UtcNow;
    }

    private static string Name => PlayerWays.NameOf(Way);

    /// Whether the player's program is on; it lists the processes, so off the UI thread.
    private static bool IsRunning(string way)
    {
        var found = Process.GetProcessesByName(PlayerExe.ProcessName(way));
        foreach (var p in found) p.Dispose();
        return found.Length > 0;
    }

    /// The player program's path (the settings', the running one's, the usual folders'), or null.
    public static string? FindExe(string way) => FindExe(way, ExeSetting(way));

    /// The path set in 설정 > 도구 > 미니 플레이어 (read on the UI thread, where the settings live).
    private static string? ExeSetting(string way) => way == PlayerWays.MusicBee ? Settings.Current.MusicBeePath : Settings.Current.FoobarPath;

    /// FindExe with the setting already read: it reads the running program's module, so off the UI thread.
    private static string? FindExe(string way, string? setting)
    {
        string? running = null;
        foreach (var p in Process.GetProcessesByName(PlayerExe.ProcessName(way)))
        {
            try
            {
                running ??= p.MainModule?.FileName;
            }
            catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
            {
            }
            p.Dispose();
        }
        return PlayerExe.Find(way, setting, running, Environment.GetEnvironmentVariable, File.Exists);
    }

    /// foobar2000 and MusicBee: a button of the player's Windows media session when it has one, else the program's command line.
    private static async Task<bool> CommandRun(string way, PlayerOp op, string? file)
    {
        bool open = op is PlayerOp.Play or PlayerOp.Add; // the others are for a player that is on
        if (!open)
        {
            if (!await Task.Run(() => IsRunning(way)))
            {
                Note = Tr($"{Name}이(가) 꺼져 있습니다 — 곡을 선택하면 함께 실행됩니다", $"{Name} is not running — selecting a track will launch it");
                return false;
            }
            if (await MediaSession.ControlAsync(way, op))
            {
                Via = "media session";
                return true;
            }
        }
        string? setting = ExeSetting(way);
        string? exe = await Task.Run(() => FindExe(way, setting));
        if (exe is null)
        {
            Note = Tr($"{Name}을(를) 찾을 수 없습니다 — 설정 > 도구 > 미니 플레이어에서 실행 파일 경로를 지정하세요", $"Could not find {Name} — set the executable path in Settings > Tools > Mini Player");
            return false;
        }
        if (PlayerCommands.Args(way, op, file) is not { } args) return false;
        try
        {
            await Task.Run(() =>
            {
                // no CreateNoWindow: a MusicBee started with it stopped answering the command lines that followed (seen once)
                var start = new ProcessStartInfo(exe) { UseShellExecute = false };
                foreach (string a in args) start.ArgumentList.Add(a);
                Bloom.Ai.ChildProcess.Spawn(start)?.Dispose();
            });
            Via = "command line";
            return true;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            Note = Tr($"{Name}을(를) 실행하지 못했습니다 · {e.Message}", $"Could not launch {Name} · {e.Message}");
            Log.Write("player: " + e.Message);
            return false;
        }
    }

    /// Asks the player how it stands (the song, the state) and keeps the answer for the view.
    public static async Task Poll()
    {
        if (!External || polling) return;
        polling = true;
        string way = Way;
        try
        {
            if (way == PlayerWays.Jriver) await JriverPoll();
            else await SessionPoll(way);
        }
        finally
        {
            polling = false;
        }
        Changed?.Invoke();
    }

    /// foobar2000 and MusicBee: the song and the state from the media session; MusicBee has none, its window's title names the song.
    private static async Task SessionPoll(string way)
    {
        var s = await MediaSession.ReadAsync(way);
        if (way != Way) return; // the way was changed meanwhile
        if (s is not null)
        {
            Note = null;
            exHas = s.Title.Length > 0;
            exTitle = s.Title;
            exArtist = s.Artist;
            exPlaying = s.Status == MediaStatus.Playing;
            exPosition = s.Position;
            exLength = s.Length;
            exAt = DateTime.UtcNow;
            return;
        }
        string title = way == PlayerWays.MusicBee ? await Task.Run(() => PlayerWindow.MusicBeeTitle()) : "";
        if (way != Way) return;
        if (title.Length > 0)
        {
            Note = null;
            exHas = true;
            exTitle = title;
            exArtist = "";
            exPosition = exLength = TimeSpan.Zero;
            return;
        }
        bool running = await Task.Run(() => IsRunning(way));
        if (way != Way) return;
        exHas = false;
        exPlaying = running && exPlaying; // a player that does not say whether it plays: what we sent holds while it is on (it is starting)
        exTitle = exArtist = "";
        exPosition = exLength = TimeSpan.Zero;
        Note = running ? Tr($"{Name}에서 현재 곡 정보를 가져올 수 없습니다", $"{Name} is not reporting the current track") : Tr($"{Name}이(가) 꺼져 있습니다", $"{Name} is not running");
    }

    // ── JRiver (MCWS) ───────────────────────────────────────────────────────────────────────────
    private static HttpClient Http() => http ??= new HttpClient { Timeout = TimeSpan.FromSeconds(4) };

    /// The Authorization header's value: the user and the stored password (DPAPI, ApiKeys), read once until the settings change.
    private static string? JriverAuth()
    {
        if (jrAuthRead) return jrAuth;
        jrAuth = Mcws.Basic(Settings.Current.JriverUser, ApiKeys.Get(JriverKey));
        jrAuthRead = true;
        return jrAuth;
    }

    /// The name the JRiver password is stored under in ApiKeys.
    public const string JriverKey = "jriver-mcws";

    /// The answer's text, or null with the note saying why (JRiver off, a wrong user, a refusal).
    private static async Task<string?> JriverGet(Func<string, string> url)
    {
        if (Mcws.Base(Settings.Current.JriverAddress) is not { } baseUrl)
        {
            Note = Tr("JRiver 주소가 올바르지 않습니다 — 설정 > 도구 > 미니 플레이어", "Invalid JRiver address — Settings > Tools > Mini Player");
            return null;
        }
        string? auth = await Task.Run(JriverAuth);
        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Get, url(baseUrl));
            if (auth is not null) req.Headers.Authorization = new AuthenticationHeaderValue("Basic", auth);
            using var res = await Http().SendAsync(req);
            if (res.StatusCode == HttpStatusCode.Unauthorized)
            {
                Note = Tr("JRiver 사용자 이름 또는 비밀번호가 올바르지 않습니다 — 설정 > 도구 > 미니 플레이어", "JRiver rejected the username or password — Settings > Tools > Mini Player");
                return null;
            }
            if (!res.IsSuccessStatusCode)
            {
                Note = Tr($"JRiver에서 요청을 거부했습니다 (HTTP {(int)res.StatusCode})", $"JRiver rejected the request (HTTP {(int)res.StatusCode})");
                return null;
            }
            return await res.Content.ReadAsStringAsync();
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            Note = Tr("JRiver에 연결할 수 없습니다 — JRiver와 웹 서비스(Media Network)가 켜져 있는지 확인하세요", "Cannot reach JRiver — is JRiver running with Web Service (Media Network) enabled?");
            return null;
        }
    }

    private static async Task<bool> JriverRun(PlayerOp op, string? file)
    {
        int start = -1; // Play: the place the new song takes in Playing Now
        if (op == PlayerOp.Play)
        {
            if (await JriverGet(b => Mcws.Url(b, "Playback/Info")) is not { } infoBody) return false;
            var info = Mcws.ParseInfo(infoBody);
            start = info.Tracks == 0 ? 0 : info.Index + 1;
            if (info.Tracks == 0) op = PlayerOp.Add; // an empty list: it goes in, and is the first
        }
        if (await JriverGet(b => Mcws.Request(b, op, file)) is not { } body) return false;
        if (Mcws.Accepted(body) && start >= 0)
        {
            if (await JriverGet(b => Mcws.PlayByIndex(b, start)) is not { } playBody) return false;
            body = playBody;
        }
        if (Mcws.Accepted(body))
        {
            Via = "MCWS";
            return true;
        }
        Note = Tr("JRiver에서 이 요청을 받아들이지 않았습니다", "JRiver did not accept this request");
        return false;
    }

    private static async Task JriverPoll()
    {
        if (await JriverGet(b => Mcws.Url(b, "Playback/Info")) is not { } body || Way != PlayerWays.Jriver)
        {
            exHas = exPlaying = false;
            exTitle = exArtist = "";
            exPosition = exLength = TimeSpan.Zero;
            return;
        }
        var info = Mcws.ParseInfo(body);
        Note = info.Ok ? null : Tr("JRiver의 응답을 읽지 못했습니다", "Could not read the response from JRiver");
        exHas = info.Has;
        exPlaying = info.Playing;
        exTitle = info.Title;
        exArtist = info.Artist;
        exPosition = info.Position;
        exLength = info.Length;
        exAt = DateTime.UtcNow;
    }
}
