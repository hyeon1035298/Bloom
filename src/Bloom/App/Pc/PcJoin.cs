using Bloom.Native;

namespace Bloom.App;

internal enum PcJoinStep
{
    Connecting,
    /// The network turned the password down.
    WrongPassword,
    /// It cannot be right: it is too short, or too long.
    BadPassword,
    /// Windows gave up, and does not say that it was the password.
    Failed,
}

/// A network that is being joined, or was not (PcState.Join). `Refused`: what Windows has stored for it did not do, and its
/// password is asked for again.
internal sealed record PcJoin(WifiNetwork Network, PcJoinStep Step, bool Refused = false)
{
    public string Words => Step switch
    {
        PcJoinStep.WrongPassword => Tr("비밀번호가 틀렸습니다", "Wrong password"),
        PcJoinStep.BadPassword => Tr("비밀번호는 8자 이상이어야 합니다", "Password must be at least 8 characters"),
        PcJoinStep.Failed => Tr("연결하지 못했습니다. 신호가 약하거나 응답이 없습니다.", "Couldn't connect. The signal is weak or the network isn't responding."),
        _ => Tr("연결 중…", "Connecting…"),
    };
}
