using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Bloom.Native;

namespace Bloom.App;

/// A PC that exists only in the pictures and tests: its switches keep what they are set to and nothing on the real one is
/// read or changed. It has no Wi-Fi, monitor or program with sound unless given one; WithAll has everything.
internal class MadeUpPc : PcSwitches
{
    public int? Level = 96, MicLevel = 80;
    public bool? SpeakersMuted = false, MicMuted = false, Bluetooth = false, Wifi;
    public bool Dark = true, Hidden, Extensions = true;
    public List<SystemControl.AudioDevice> Devices = [], Microphones = [];
    public List<SoundSession> Programs = [];
    public double Loudness;

    public WifiAdapter? Adapter;
    public List<WifiNetwork> Networks = [];
    /// The one every network takes.
    public const string Password = "password";
    /// What a join and a pairing take.
    public int TakesMs = 600;

    public List<BluetoothDevice> Paired = [], InReach = [];
    /// The devices that ask for something more than a yes: by name, what they ask and the number of it.
    public Dictionary<string, (BluetoothQuestion Question, string Number)> Asks = [];

    public List<PcScreen> Screens = [];
    public bool? Night = false, Quiet = false;
    public double? Cpu = 30;
    public (ulong Total, ulong Free)? Room = (100UL << 30, 45UL << 30);
    public List<PcDrive> Disks = [];
    public int? OwnBattery;
    public PcTraffic Traffic = new(TrafficState.Offline);
    public PowerAbilities Abilities = new(Sleep: true, ShutDown: true);

    /// What the pictures of the system window and the home's system parts show.
    public static MadeUpPc WithAll()
    {
        static WifiNetwork Network(string name, int signal, WifiSecurity security = WifiSecurity.Wpa2, bool connected = false) => new(Convert.ToHexString(System.Text.Encoding.UTF8.GetBytes(name)), name, security, signal, connected ? name : null, connected);
        static BluetoothDevice Device(string name, string category, bool connected = false, int? battery = null) => new(name, null, name, category, connected, battery);
        return new MadeUpPc
        {
            Level = 62,
            Devices = [new("headphones", Tr("헤드폰 2", "Headphones 2"), true), new("speakers", Tr("모니터 스피커", "Monitor speakers"), false), new("wireless", "WH-1000XM5", false) { Bluetooth = true }],
            Microphones = [new("microphone", Tr("마이크 1", "Microphone 1"), true)],
            Programs =
            [
                new("spotify", "Spotify", null, false, 48, false),
                new("whale", Tr("웨일", "Whale"), null, false, 70, false),
                new("discord", "Discord", null, false, 85, false),
                new("obs", "OBS", null, false, 30, true),
            ],
            Loudness = 0.14,
            Wifi = true,
            Adapter = new(Guid.Empty, "Wi-Fi", WifiLink.Connected, "Bloom_5G", 5),
            Networks = [Network("Bloom_5G", 90, connected: true), Network("studio-2F", 80), Network("KT_GiGA_5G_2F1A", 60), Network("cafe_guest", 40, WifiSecurity.Open), Network("U+Net7C10", 20)],
            Bluetooth = true,
            Paired = [Device("WH-1000XM5", "Audio.Headphone", true, 82), Device("MX Master 3S", "Input.Mouse", true, 45), Device(Tr("Xbox 컨트롤러", "Xbox Controller"), "Input.Gaming")],
            InReach = [Device("Galaxy Buds3", "Audio.Headphone"), Device("Keychron K3", "Input.Keyboard"), Device("Pixel 9", "Communication.Phone"), Device("HC-05", "")],
            Asks = new()
            {
                ["Keychron K3"] = (BluetoothQuestion.TypeOnDevice, "482913"),
                ["Pixel 9"] = (BluetoothQuestion.SameNumber, "135790"),
                ["HC-05"] = (BluetoothQuestion.EnterPin, "1234"),
            },
            Screens = [new("panel", "", BuiltIn: true, Primary: true, 95), new("desk", "DELL U2723QE", BuiltIn: false, Primary: false, 60)],
            Disks = [new(@"C:\", "", false, 945L << 30, 312L << 30)],
            Traffic = new(TrafficState.Known, 84e6, 12e6),
        };
    }

    public override bool AtOnce => true;

    // ── sound ───────────────────────────────────────────────────────────────────────────────────
    public override int? Volume => Level;

    public override bool? Muted(bool mic) => mic ? MicMuted : SpeakersMuted;

    public override SoundVolume? VolumeOf(bool mic) => (mic ? MicLevel : Level) is { } level && Muted(mic) is { } muted ? new SoundVolume(level, muted) : null;

    public override List<SystemControl.AudioDevice> Outputs() => [.. Devices];

    public override List<SystemControl.AudioDevice> Inputs() => [.. Microphones];

    public override bool SetVolume(int percent)
    {
        if (Level is null) return false;
        Level = percent;
        return true;
    }

    public override bool SetVolumeOf(bool mic, double percent)
    {
        if (VolumeOf(mic) is null) return false;
        if (mic) MicLevel = (int)Math.Round(percent);
        else Level = (int)Math.Round(percent);
        return true;
    }

    public override bool SetMuted(bool mic, bool on)
    {
        if (mic) MicMuted = on;
        else SpeakersMuted = on;
        return true;
    }

    public override bool CanSetDefaultDevice => true;

    public override bool SetDefaultOutput(string id)
    {
        Devices = Devices.ConvertAll(d => d with { Default = d.Id == id });
        return true;
    }

    public override bool SetDefaultInput(string id)
    {
        Microphones = Microphones.ConvertAll(d => d with { Default = d.Id == id });
        return true;
    }

    public override List<SoundSession> Sessions() => [.. Programs];

    public override bool SetSessionVolume(string id, double percent) => Change(Programs, s => s.Id == id, s => s with { Percent = percent });

    public override bool SetSessionMuted(string id, bool muted) => Change(Programs, s => s.Id == id, s => s with { Muted = muted });

    public override IDisposable? WatchSound(Action<SoundNews> tell) => null;

    public override SoundMeter? OpenMeter(bool listen) => null;

    public override double Peak(SoundMeter? meter) => Loudness;

    // ── radios, Wi-Fi ───────────────────────────────────────────────────────────────────────────
    public override Task<bool?> Radio(int kind) => Task.FromResult(kind == SystemControl.Bluetooth ? Bluetooth : Wifi);

    public override RadioState RadioStands(int kind) => (kind == SystemControl.Bluetooth ? Bluetooth : Wifi) switch
    {
        null => RadioState.Missing,
        true => RadioState.On,
        false => RadioState.Off,
    };

    public override Task<bool> SetRadio(int kind, bool on)
    {
        if (kind == SystemControl.Bluetooth) Bluetooth = on;
        else Wifi = on;
        return Task.FromResult(true);
    }

    public override IDisposable? WatchRadio(int kind, Action turned) => null;

    public override List<WifiAdapter> WifiAdapters() => Adapter is null ? [] : [Wifi == true ? Adapter : Adapter with { Link = WifiLink.Off, Network = null, Bars = null }];

    public override (List<WifiNetwork>? Networks, WifiNoList Why) WifiNetworks(Guid adapter) => (Wifi == true ? [.. Networks] : [], default);

    public override bool ScanWifi(Guid adapter) => false;

    public override IDisposable? WatchWifi(Action<WifiNews> tell) => null;

    public override WifiJoinEnd JoinWifi(WifiAttempt attempt, Guid adapter, WifiNetwork network, string? password, bool automatic)
    {
        Thread.Sleep(TakesMs);
        if (attempt.IsCalledOff) return WifiJoinEnd.CalledOff;
        if (password is not null && password != Password) return WifiJoinEnd.WrongPassword;
        Networks = Networks.ConvertAll(n => n with { Connected = n.Is(network), Profile = n.Is(network) ? n.Name : n.Profile });
        Adapter = Adapter! with { Link = WifiLink.Connected, Network = network.Name, Bars = Math.Min(network.Signal / 20 + 1, 5) };
        return WifiJoinEnd.Joined;
    }

    public override bool LeaveWifi(Guid adapter)
    {
        Networks = Networks.ConvertAll(n => n with { Connected = false });
        Adapter = Adapter! with { Link = WifiLink.Disconnected, Network = null, Bars = null };
        return true;
    }

    public override bool ForgetWifi(Guid adapter, string profile)
    {
        if (Networks.Exists(n => n.Connected && n.Profile == profile)) LeaveWifi(adapter);
        return Change(Networks, n => n.Profile == profile, n => n with { Profile = null });
    }

    // ── Bluetooth ───────────────────────────────────────────────────────────────────────────────
    public override List<BluetoothDevice> PairedDevices() => [.. Paired];

    public override IDisposable? WatchBluetooth(Action changed) => null;

    public override IDisposable? SearchBluetooth(Action<List<BluetoothDevice>> found)
    {
        found([.. InReach]);
        return null;
    }

    public override BluetoothPairEnd Pair(BluetoothPairing pairing, string id, Func<BluetoothQuestion, string, BluetoothAnswer> ask)
    {
        Thread.Sleep(TakesMs);
        var (question, number) = Asks.GetValueOrDefault(id, (BluetoothQuestion.Confirm, ""));
        var answer = ask(question, question == BluetoothQuestion.EnterPin ? "" : number);
        if (!answer.Yes) return BluetoothPairEnd.Refused;
        if (question == BluetoothQuestion.EnterPin && answer.Pin != number) return BluetoothPairEnd.WrongPin;
        Thread.Sleep(question == BluetoothQuestion.TypeOnDevice ? 4 * TakesMs : TakesMs);
        if (!pairing.Done()) return BluetoothPairEnd.Refused;
        Paired = [.. Paired, .. InReach.Where(d => d.Id == id).Select(d => d with { Connected = true })];
        return BluetoothPairEnd.Paired;
    }

    public override bool RemoveDevice(string id)
    {
        Paired = [.. Paired.Where(d => d.Id != id)];
        return true;
    }

    // ── screens and looks ───────────────────────────────────────────────────────────────────────
    public override List<BrightScreen> OpenScreens() => Screens.ConvertAll<BrightScreen>(s => new MadeUpScreen(this, s));

    private sealed class MadeUpScreen(MadeUpPc pc, PcScreen screen) : BrightScreen(screen.Id, screen.Name, screen.BuiltIn, screen.Primary)
    {
        public override int? Read() => (int?)pc.Screens.Find(s => s.Id == Id)?.Percent;

        public override bool Set(int percent) => Change(pc.Screens, s => s.Id == Id, s => s with { Percent = percent });
    }

    public override IDisposable? WatchScreens(Action changed, Action<int> panel) => null;

    public override bool DarkMode => Dark;

    public override bool SetDarkMode(bool on)
    {
        Dark = on;
        return true;
    }

    public override IDisposable? WatchDarkMode(Action changed) => null;

    public override bool? NightLightOn => Night;

    public override IDisposable? WatchNightLight(Action changed) => null;

    public override bool? DoNotDisturbOn => Quiet;

    public override IDisposable? WatchDoNotDisturb(Action changed) => null;

    // ── load, drives, power ─────────────────────────────────────────────────────────────────────
    public override Func<double?> MeasureCpu() => () => Cpu;

    public override (ulong Total, ulong Free)? Memory => Room;

    public override List<PcDrive> Drives() => [.. Disks];

    public override IDisposable? WatchDrives(Action changed) => null;

    public override int? Battery => OwnBattery;

    public override Func<PcTraffic> MeasureTraffic() => () => Traffic;

    public override PowerAbilities PowerAbilities => Abilities;

    public override bool Sleep() => true;

    public override void DisplayOff()
    {
    }

    public override bool Lock() => true;

    public override bool Restart() => true;

    public override bool ShutDown() => true;

    public override bool SignOut() => true;

    public override Task<bool> OpenSettings(string page) => Task.FromResult(true);

    // ── Explorer, recycle bin ───────────────────────────────────────────────────────────────────
    public override bool HiddenFilesShown => Hidden;
    public override bool ExtensionsShown => Extensions;

    protected override long? RecycleBytes() => 1229L << 20;

    public override bool SetHiddenFiles(bool on)
    {
        Hidden = on;
        return true;
    }

    public override bool SetExtensions(bool on)
    {
        Extensions = on;
        return true;
    }

    public override bool EmptyRecycleBin() => true;

    private static bool Change<T>(List<T> all, Predicate<T> which, Func<T, T> to)
    {
        int at = all.FindIndex(which);
        if (at < 0) return false;
        all[at] = to(all[at]);
        return true;
    }
}
