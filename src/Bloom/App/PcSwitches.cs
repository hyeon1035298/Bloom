using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.App;

/// What Bloom reads and switches of the PC it runs on: the system view through its Engine, the system window and the home's
/// system parts through PcState, which has all of it off the UI thread. The pictures put a made-up PC here
/// (App\Qa\MadeUpPc), so taking them never changes the sound, the theme, the network or the recycle bin.
internal class PcSwitches
{
    public static PcSwitches Now = new();

    /// It answers without delay and announces nothing: PcState needs no threads for it and reads it once.
    public virtual bool AtOnce => false;

    // ── sound ───────────────────────────────────────────────────────────────────────────────────
    /// 0…100; null: no output device.
    public virtual int? Volume => SystemControl.Volume;

    /// The speakers or the microphone; null: none.
    public virtual bool? Muted(bool mic) => SystemControl.Muted(mic);

    /// Both in one reading.
    public virtual SoundVolume? VolumeOf(bool mic) => Sound.Volume(mic);

    public virtual List<SystemControl.AudioDevice> Outputs() => Sound.Devices(mic: false);

    public virtual List<SystemControl.AudioDevice> Inputs() => Sound.Devices(mic: true);

    /// Turns a muted output on again.
    public virtual bool SetVolume(int percent) => SystemControl.SetVolume(percent);

    /// Leaves the muting as it is.
    public virtual bool SetVolumeOf(bool mic, double percent) => Sound.SetVolume(mic, percent);

    public virtual bool SetMuted(bool mic, bool on) => SystemControl.SetMuted(mic, on);

    public virtual bool CanSetDefaultDevice => SystemControl.CanSetDefaultDevice();

    public virtual bool SetDefaultOutput(string id) => SystemControl.SetDefaultDevice(id);

    public virtual bool SetDefaultInput(string id) => SystemControl.SetDefaultDevice(id);

    public virtual List<SoundSession> Sessions() => Sound.Sessions();

    public virtual bool SetSessionVolume(string id, double percent) => Sound.SetSessionVolume(id, percent);

    public virtual bool SetSessionMuted(string id, bool muted) => Sound.SetSessionMuted(id, muted);

    public virtual IDisposable? WatchSound(Action<SoundNews> tell) => new SoundWatch(tell);

    public virtual SoundMeter? OpenMeter(bool listen) => SoundMeter.Open(listen);

    /// 0 to 1 of the microphone `meter` was opened for.
    public virtual double Peak(SoundMeter? meter) => meter?.Peak() ?? 0;

    // ── radios, Wi-Fi ───────────────────────────────────────────────────────────────────────────
    /// SystemControl.Wifi or Bluetooth; null: this PC has none.
    public virtual Task<bool?> Radio(int kind) => SystemControl.Radio(kind);

    public virtual RadioState RadioStands(int kind) => SystemControl.RadioStands(kind);

    public virtual Task<bool> SetRadio(int kind, bool on) => SystemControl.SetRadio(kind, on);

    public virtual IDisposable? WatchRadio(int kind, Action turned) => SystemControl.WatchRadio(kind, turned);

    public virtual List<WifiAdapter> WifiAdapters() => Wifi.Adapters();

    public virtual (List<WifiNetwork>? Networks, WifiNoList Why) WifiNetworks(Guid adapter) => Wifi.Networks(adapter);

    public virtual bool ScanWifi(Guid adapter) => Wifi.Scan(adapter);

    public virtual IDisposable? WatchWifi(Action<WifiNews> tell) => WifiWatch.Open(tell);

    public virtual WifiJoinEnd JoinWifi(WifiAttempt attempt, Guid adapter, WifiNetwork network, string? password, bool automatic) => attempt.Run(adapter, network, password, automatic);

    public virtual bool LeaveWifi(Guid adapter) => Wifi.Leave(adapter);

    public virtual bool ForgetWifi(Guid adapter, string profile) => Wifi.Forget(adapter, profile);

    // ── Bluetooth ───────────────────────────────────────────────────────────────────────────────
    public virtual List<BluetoothDevice> PairedDevices() => BluetoothDevices.Paired();

    public virtual IDisposable? WatchBluetooth(Action changed) => BluetoothDevices.Watch(changed);

    public virtual IDisposable? SearchBluetooth(Action<List<BluetoothDevice>> found) => new BluetoothSearch(found);

    public virtual BluetoothPairEnd Pair(BluetoothPairing pairing, string id, Func<BluetoothQuestion, string, BluetoothAnswer> ask) => pairing.Run(id, ask);

    public virtual bool RemoveDevice(string id) => BluetoothPairing.Remove(id);

    // ── screens and looks ───────────────────────────────────────────────────────────────────────
    public virtual List<BrightScreen> OpenScreens() => BrightScreen.Open();

    public virtual IDisposable? WatchScreens(Action changed, Action<int> panel) => new ScreenWatch(changed, panel);

    public virtual bool DarkMode => SystemControl.DarkMode;

    public virtual bool SetDarkMode(bool on) => SystemControl.SetDarkMode(on);

    public virtual IDisposable? WatchDarkMode(Action changed) => SystemControl.WatchDarkMode(changed);

    /// Null: Windows does not say.
    public virtual bool? NightLightOn => NightLight.Read();

    public virtual IDisposable? WatchNightLight(Action changed) => NightLight.Watch(changed);

    /// Null: Windows does not say.
    public virtual bool? DoNotDisturbOn => QuietMode.Read();

    public virtual IDisposable? WatchDoNotDisturb(Action changed) => QuietMode.Watch(changed);

    // ── load, drives, power ─────────────────────────────────────────────────────────────────────
    /// Measures from one asking to the next.
    public virtual Func<double?> MeasureCpu() => new CpuMeter().Percent;

    public virtual (ulong Total, ulong Free)? Memory => Win32.Memory();

    public virtual List<PcDrive> Drives() => PcDrive.Read();

    public virtual IDisposable? WatchDrives(Action changed) => PcDrive.Watch(changed);

    /// Null: the PC has none.
    public virtual int? Battery => PowerControl.Battery();

    /// Measures from one asking to the next.
    public virtual Func<PcTraffic> MeasureTraffic() => new TrafficMeter().Read;

    public virtual PowerAbilities PowerAbilities => PowerControl.Abilities();

    public virtual bool Sleep() => SystemControl.Sleep();

    public virtual void DisplayOff() => SystemControl.DisplayOff();

    public virtual bool Lock() => Win32.LockWorkStation();

    public virtual bool Restart() => PowerControl.Restart();

    public virtual bool ShutDown() => PowerControl.ShutDown();

    public virtual bool SignOut() => PowerControl.SignOut();

    /// A page of Windows' settings (WindowsPage).
    public virtual Task<bool> OpenSettings(string page) => Launch.Start("ms-settings:" + page);

    // ── Explorer, recycle bin ───────────────────────────────────────────────────────────────────
    public virtual bool HiddenFilesShown => SystemControl.HiddenFilesShown;
    public virtual bool ExtensionsShown => SystemControl.ExtensionsShown;

    public virtual bool SetHiddenFiles(bool on) => SystemControl.SetHiddenFiles(on);

    public virtual bool SetExtensions(bool on) => SystemControl.SetExtensions(on);

    private Task<long?>? binSize;

    /// Redraws share the same read, even for a bin that takes seconds to walk.
    public Task<long?> BinSize() => binSize is { IsCompleted: false } read ? read : binSize = Task.Run(RecycleBytes);

    protected virtual long? RecycleBytes() => SystemControl.RecycleBytes();

    public virtual bool EmptyRecycleBin() => SystemControl.EmptyRecycleBin();
}
