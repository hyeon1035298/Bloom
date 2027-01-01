using System;
using System.Collections.Generic;
using Bloom.Search;

namespace Bloom.App;

internal enum PcEndingKind
{
    Lock,
    Sleep,
    Restart,
    ShutDown,
}

/// A way of leaving the PC, as the power part and the power menu have it. `Can`: false where this PC or its administrator
/// does not allow it. `Question`: what is asked first, as unsaved work may be lost.
internal sealed record PcEnding(PcEndingKind Kind, char Glyph, string Name, bool Can, string? Question = null)
{
    /// The lock, then those of the power menu.
    public static List<PcEnding> All(PcState pc)
    {
        bool sleeps = pc.Power?.Sleep != false, ends = pc.Power?.ShutDown != false; // not read yet: as on most PCs
        return
        [
            new(PcEndingKind.Lock, G.Lock, Tr("잠금", "Lock"), true),
            new(PcEndingKind.Sleep, '\uE708', Tr("절전", "Sleep"), sleeps),
            new(PcEndingKind.Restart, G.Refresh, Tr("다시 시작", "Restart"), ends, Tr("PC를 다시 시작합니다. 저장하지 않은 내용은 사라질 수 있습니다.", "Your PC will restart. Unsaved work may be lost.")),
            new(PcEndingKind.ShutDown, G.Power, Tr("시스템 종료", "Shut Down"), ends, Tr("PC를 종료합니다. 저장하지 않은 내용은 사라질 수 있습니다.", "Your PC will shut down. Unsaved work may be lost.")),
        ];
    }

    /// `save`: what Bloom writes before the PC sleeps.
    public void Do(PcState pc, Action save)
    {
        switch (Kind)
        {
            case PcEndingKind.Lock:
                pc.Lock();
                break;
            case PcEndingKind.Sleep:
                save();
                pc.Sleep();
                break;
            case PcEndingKind.Restart:
                pc.Restart();
                break;
            default:
                pc.ShutDown();
                break;
        }
    }
}
