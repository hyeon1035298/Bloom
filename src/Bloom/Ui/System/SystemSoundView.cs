using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Native;

namespace Bloom.Ui;

/// The sound's page: what it comes out of, the mixer, and the microphone with how loud it is there.
internal sealed class SystemSoundView : SystemPageView
{
    /// The ruler of the microphone's level, and what of its height takes a press.
    private const double MeterWide = 74, MeterHigh = 10, MeterPressed = 28;

    private readonly TextBlock none = SystemPieces.Words();
    private readonly FrameworkElement mixerCaption, mixer;
    private readonly KeptRows<SystemControl.AudioDevice, SystemOutput> outputs;
    private readonly SeatedName microphone = new();
    private readonly SystemRow microphones;
    private readonly SwitchKey turn;
    private readonly GaugeBar meter = new(MeterHigh) { Width = MeterWide, VerticalAlignment = VerticalAlignment.Center };
    private readonly InvokeBorder listen;

    public SystemSoundView(SystemContext context, SystemMenus menus) : base(context, menus)
    {
        var list = new StackPanel();
        outputs = new(list, device => device.Id, device => new SystemOutput(device, menus), (row, device) => row.Show(device));
        Children.Add(SystemPieces.Caption(Tr("출력", "Output"), first: true));
        Children.Add(SystemPieces.Rows(new StackPanel { Children = { list, none } }));

        Children.Add(mixerCaption = SystemPieces.Caption(PcPart.Mixer.Name));
        Children.Add(mixer = SystemPieces.Region(SystemPieces.Mixer(Pc)));

        turn = new SwitchKey(on => PcRow.Turn(PcPart.Microphone, Pc, on)) { Margin = SwitchKey.Room(SystemLines.EndGap, 0) };
        turn.TakeKeyboard(SwitchKey.Past);
        listen = new InvokeBorder(() => Pages.Listen(true)) { Child = meter, Height = MeterPressed, Background = System.Windows.Media.Brushes.Transparent, Margin = new Thickness(SystemLines.EndGap, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        AutomationProperties.SetName(listen, ListenWords);
        listen.TakePointer();
        listen.TakeKeyboard();
        SystemRow row = null!;
        row = microphones = SystemRow.Alone(microphone, () => Menus.Microphones(row), turn, listen);
        Children.Add(SystemPieces.Each([microphones]));
        IsVisibleChanged += (_, _) =>
        {
            Pc.LevelChanged -= Hear;
            if (IsVisible) Pc.LevelChanged += Hear;
        };
        Read();
    }

    private static string ListenWords => Tr("마이크를 켜고 소리 크기 보기", "Turn on the mic to see its level");

    private void Hear() => meter.Share = Pc.Level;

    public override void Read()
    {
        outputs.Show(Pc.Outputs ?? []);
        Show(none, outputs.Count == 0);
        SystemPieces.Say(none, Pc.Outputs is null ? PcWords.Checking : PcWords.NoOutput);
        bool empty = Pc.Output.IsMissing && Pc.Outputs is { Count: 0 } && Pc.Mixer is { Count: 0 };
        Show(mixerCaption, !empty);
        Show(mixer, !empty);

        var now = Pc.Microphone;
        string title = now.IsMissing ? PcWords.NoMicrophone : now.IsRead ? Pc.DefaultMicrophone?.Name ?? PcPart.Microphone.Name : PcWords.Checking;
        bool on = now.Value is { Muted: false };
        microphone.Show(new PcRow(PcPart.Microphone.Glyph, title, "", Lit: on, Off: now.Value is null));
        microphones.IsEnabled = now.Value is not null;
        AutomationProperties.SetName(microphones, title);
        Show(turn, now.Value is not null);
        Show(listen, now.Value is not null);
        turn.Show(PcPart.Microphone.Name, on);
        listen.ToolTip = Pages.Listens ? null : ListenWords;
        Hear();
    }
}
