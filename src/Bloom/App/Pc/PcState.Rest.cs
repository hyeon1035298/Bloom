using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Bloom.Native;

namespace Bloom.App;

/// The looks, the load, the drives, the power, and what is done once.
internal sealed partial class PcState
{
    private const int LoadMs = 1000, DrivesMs = 30_000, BatteryMs = 60_000;
    /// What is measured from one reading to the next has its second one this soon.
    private const int SoonMs = 400;

    private bool? darkMode;
    private PcValue<bool?> nightLight, doNotDisturb;
    private double? cpuPercent;
    private (ulong Total, ulong Free)? memory;
    private IReadOnlyList<PcDrive>? drives;
    private PcValue<int?> battery;
    private PcTraffic? traffic;
    private PowerAbilities? power;

    private Func<double?>? cpuMeter; // the worker's, as the other
    private Func<PcTraffic>? trafficMeter;

    public bool? DarkMode => darkMode;

    /// Missing: Windows does not say. Both are turned in Windows' settings only: WindowsPage.NightLight and DoNotDisturb.
    public PcValue<bool?> NightLight => nightLight;
    public PcValue<bool?> DoNotDisturb => doNotDisturb;

    /// 0 to 100.
    public double? Cpu => cpuPercent;
    /// In bytes.
    public (ulong Total, ulong Free)? Memory => memory;

    public IReadOnlyList<PcDrive>? Drives => drives;

    /// The PC's own, 0 to 100; missing: it has none. Those of its devices are PairedDevices'.
    public PcValue<int?> Battery => battery;

    public PcTraffic? Traffic => traffic;

    public PowerAbilities? Power => power;

    public void SetDarkMode(bool on)
    {
        Put(ref darkMode, on);
        Ask(rest, () => Unless(pc.SetDarkMode(on)), () => Again(PcWant.DarkMode, ReadDarkMode));
    }

    // Once, and at once: a screen that wants the user to say yes first asks before it calls these.

    /// A key or the mouse wakes it.
    public void DisplayOff() => pc.DisplayOff();

    public void Lock() => Ask(rest, () => Unless(pc.Lock()));

    public void Sleep() => Ask(rest, () => Unless(pc.Sleep()));

    public void SignOut() => Ask(rest, () => Unless(pc.SignOut()));

    public void Restart() => Ask(rest, () => pc.Restart() ? null
        : Tr("다시 시작하지 못했습니다. 작업 내용을 저장하고 Windows 시작 메뉴에서 다시 시작하세요", "Could not restart. Save your work and restart from the Windows Start menu"));

    public void ShutDown() => Ask(rest, () => pc.ShutDown() ? null
        : Tr("시스템을 종료하지 못했습니다. 작업 내용을 저장하고 Windows 시작 메뉴에서 종료하세요", "Could not shut down. Save your work and shut down from the Windows Start menu"));

    /// One of WindowsPage.
    public void OpenSettings(string page) => _ = pc.OpenSettings(page).ContinueWith(opened => Tell(null, () =>
    {
        if (!opened.Result) Say(PcMessageKind.NotChanged, NotChanged);
    }), TaskScheduler.Default);

    // ── the worker's ────────────────────────────────────────────────────────────────────────────
    private void BeginRest(PcHold hold)
    {
        switch (hold.Want)
        {
            case PcWant.DarkMode:
                hold.Keep(() => pc.WatchDarkMode(() => Again(hold, ReadDarkMode)));
                ReadDarkMode(hold);
                break;
            case PcWant.NightLight:
                hold.Keep(() => pc.WatchNightLight(() => Again(hold, ReadNightLight)));
                ReadNightLight(hold);
                break;
            case PcWant.DoNotDisturb:
                hold.Keep(() => pc.WatchDoNotDisturb(() => Again(hold, ReadDoNotDisturb)));
                ReadDoNotDisturb(hold);
                break;
            case PcWant.Load:
                cpuMeter = pc.MeasureCpu();
                ReadLoad(hold);
                rest.Every(hold, ReadLoad, LoadMs, SoonMs);
                break;
            case PcWant.Drives:
                hold.Keep(() => pc.WatchDrives(() => Again(hold, ReadDrives)));
                ReadDrives(hold);
                rest.Every(hold, ReadDrives, DrivesMs);
                break;
            case PcWant.Battery:
                ReadBattery(hold);
                rest.Every(hold, ReadBattery, BatteryMs);
                break;
            case PcWant.Traffic:
                trafficMeter = pc.MeasureTraffic();
                ReadTraffic(hold);
                rest.Every(hold, ReadTraffic, LoadMs, SoonMs);
                break;
            case PcWant.Power:
                var can = pc.PowerAbilities;
                Tell(hold, () => Put(ref power, can));
                break;
        }
    }

    private void ReadDarkMode(PcHold hold)
    {
        bool dark = pc.DarkMode;
        Tell(hold, () => Put(ref darkMode, dark));
    }

    private void ReadNightLight(PcHold hold)
    {
        bool? on = pc.NightLightOn;
        Tell(hold, () => Put(ref nightLight, new(on)));
    }

    private void ReadDoNotDisturb(PcHold hold)
    {
        bool? on = pc.DoNotDisturbOn;
        Tell(hold, () => Put(ref doNotDisturb, new(on)));
    }

    private void ReadLoad(PcHold hold)
    {
        var (cpu, room) = (cpuMeter!(), pc.Memory);
        Tell(hold, () =>
        {
            if (cpu is not null) Put(ref cpuPercent, cpu);
            Put(ref memory, room);
        });
    }

    private void ReadDrives(PcHold hold)
    {
        var all = pc.Drives();
        Tell(hold, () => Put(ref drives, all));
    }

    private void ReadBattery(PcHold hold)
    {
        int? percent = pc.Battery;
        Tell(hold, () => Put(ref battery, new(percent)));
    }

    private void ReadTraffic(PcHold hold)
    {
        var now = trafficMeter!();
        Tell(hold, () => Put(ref traffic, now));
    }
}
