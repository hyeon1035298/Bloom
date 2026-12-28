using Bloom.Native;

namespace Bloom.App;

internal enum PcPairStep
{
    /// The device or Windows is at work.
    Working,
    /// `Number` is on the device too: are they alike? PcState.Answer tells.
    SameNumber,
    /// `Number` is to be typed on the device. Nothing is to be answered here.
    TypeOnDevice,
    /// The number the device shows, or has in its papers, is wanted. PcState.Answer tells it.
    EnterPin,
    /// It was not paired: `End` says why.
    Failed,
}

/// A device that is being paired, or was not (PcState.Pair).
internal sealed record PcPairing(BluetoothDevice Device, PcPairStep Step, string Number = "", BluetoothPairEnd End = default)
{
    public string Words => Step switch
    {
        PcPairStep.SameNumber => Tr("기기에 보이는 번호와 같습니까?", "Is this the number on the device?"),
        PcPairStep.TypeOnDevice => Tr("기기에서 이 번호를 입력하고 Enter를 누르세요", "Type this number on the device, then press Enter"),
        PcPairStep.EnterPin => Tr("기기에 보이는 번호나 설명서의 PIN을 입력하세요", "Enter the number shown on the device, or the PIN from its manual"),
        PcPairStep.Failed => End switch
        {
            BluetoothPairEnd.Refused => Tr("기기가 연결을 거절했습니다", "The device refused the connection"),
            BluetoothPairEnd.NoAnswer => Tr("기기가 응답하지 않습니다. 전원이 켜져 있고 연결 대기 상태인지 확인하세요.", "The device isn't responding. Make sure it's turned on and in pairing mode."),
            BluetoothPairEnd.WrongPin => Tr("번호가 맞지 않습니다", "The number doesn't match"),
            _ => Tr("연결하지 못했습니다. 다시 시도하세요.", "Couldn't connect. Try again."),
        },
        _ => Tr("연결 중…", "Connecting…"),
    };
}
