namespace Bloom.App;

internal enum PcMessageKind
{
    /// Windows did not do what was asked of it.
    NotChanged,
    /// A network was joined.
    Joined,
    /// One was, and Windows did not store its password: it asks for that again the next time.
    JoinedOnce,
    /// One was not; PcState.Joining says it too, and stays.
    NotJoined,
    /// A device that is being paired wants to know something (PcState.Pairing).
    Question,
    Paired,
    /// A device was not paired; PcState.Pairing says it too, and stays.
    NotPaired,
}

/// Something a screen has to say once. `About`: the name of the network or the device.
internal sealed record PcMessage(PcMessageKind Kind, string Words, string About = "");
