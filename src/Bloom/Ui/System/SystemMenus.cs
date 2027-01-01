using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using Bloom.App;
using Bloom.Native;
using Bloom.Search;

namespace Bloom.Ui;

/// The menus of the system window: what a row or the power key leaves to choose.
internal sealed class SystemMenus(SystemContext context)
{
    private PcState Pc => context.Pc;

    private ActionItem Windows(string title, string page) => new() { Title = title, Glyph = G.Settings, Run = () => context.OpenWindows(page) };

    public void Power(FrameworkElement under) => context.Menu.Open(Endings(under), under, PcPart.Power.Name);

    /// The ways of leaving the PC but the lock, which has a key of its own.
    internal List<ActionItem> Endings(FrameworkElement under) =>
        [.. PcEnding.All(Pc).Where(ending => ending.Can && ending.Kind != PcEndingKind.Lock).Select(ending => new ActionItem { Title = ending.Name, Glyph = ending.Glyph, Run = () => Leave(ending, under) })];

    /// Leaves the PC. Where something may be lost it asks first, and the window stays, to say so where Windows refuses.
    public void Leave(PcEnding ending, FrameworkElement under)
    {
        if (ending.Question is null)
        {
            context.Close();
            ending.Do(Pc, context.Save);
            return;
        }
        context.Menu.Ask(Yes(ending), under, ending.Question);
    }

    internal ActionItem Yes(PcEnding ending) => new() { Title = ending.Name, Glyph = ending.Glyph, Danger = true, Run = () => ending.Do(Pc, context.Save) };

    /// Of the network the PC is on.
    public void Network(FrameworkElement under)
    {
        if (Pc.Wifi?.Network is not { } name) return;
        List<ActionItem> items = [new() { Title = Tr("연결 끊기", "Disconnect"), Glyph = G.Close, Run = Pc.LeaveNetwork }];
        if (Pc.ConnectedNetwork is { Profile: not null } stored)
            items.Add(Asked(Tr("네트워크 지우기", "Forget network"), () => Pc.ForgetNetwork(stored), under,
                Tr($"‘{name}’ 네트워크와 저장된 비밀번호를 지웁니다.", $"Forget ‘{name}’ and its saved password?")));
        items.Add(Windows(Tr("네트워크 설정", "Network settings"), WindowsPage.Wifi));
        context.Menu.Open(items, under, name);
    }

    /// Of a paired device. Only Windows itself connects and disconnects one.
    public void Device(BluetoothDevice device, FrameworkElement under) => context.Menu.Open(
        [
            Windows(device.Connected ? Tr("Windows 설정에서 연결 끊기", "Disconnect in Windows Settings") : Tr("Windows 설정에서 연결", "Connect in Windows Settings"), WindowsPage.Bluetooth),
            Asked(Tr("기기 제거", "Remove device"), () => Pc.RemoveDevice(device), under,
                Tr($"‘{device.Name}’ 기기를 제거합니다. 다시 쓰려면 새로 연결해야 합니다.", $"Remove ‘{device.Name}’? You will need to pair it again to use it.")),
        ],
        under, device.Name);

    /// A line that does what cannot be undone, once `question` has had its yes.
    private ActionItem Asked(string title, Action act, FrameworkElement under, string question)
    {
        ActionItem Line(Action run) => new() { Title = title, Glyph = G.Delete, Danger = true, Run = run };
        return Line(() => context.Menu.Ask(Line(act), under, question));
    }

    /// Of the microphones to choose from.
    public void Microphones(FrameworkElement under) => context.Menu.Open(
        [
            .. (Pc.Microphones ?? []).Select(device => new ActionItem { Title = device.Name, Glyph = device.Default ? G.Check : PcPart.Microphone.Glyph, Run = () => Choose(device) }),
            Windows(Tr("소리 설정", "Sound settings"), WindowsPage.Sound),
        ],
        under, PcPart.Microphone.Name);

    public void Choose(SystemControl.AudioDevice device)
    {
        if (!device.Default) Pc.ChooseDevice(device);
    }
}
