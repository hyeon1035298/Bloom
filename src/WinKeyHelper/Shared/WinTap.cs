using System;

namespace Bloom.WinKey;

/// One low-level keyboard hook's view of the Win key: a Win key pressed and released on its own is a tap; Win with
/// any other key, or with Shift/Ctrl/Alt already held, is a combination and left to Windows. Bloom's own hook and
/// the elevated helper's both keep one.
internal sealed class WinTap
{
    public const uint VK_SHIFT = 0x10, VK_CONTROL = 0x11, VK_MENU = 0x12, VK_LWIN = 0x5B, VK_RWIN = 0x5C, VK_MASK = 0xE8;

    private readonly bool[] downNow = new bool[256];
    private uint winDown;
    private bool combo, both;

    /// The Win key held now, as this hook saw it (0: none).
    public uint WinDown => winDown;

    /// One key event. `own`: injected by a hook (WinKeyProtocol.OwnTag). True: a tap just ended — the caller
    /// swallows this release and replays it behind the mask key.
    public bool Key(uint vk, bool down, bool up, bool own, Func<uint, bool> held)
    {
        if (vk is not (VK_LWIN or VK_RWIN))
        {
            if (!own && (down || up))
            {
                if (winDown != 0) combo = true;
                if (vk < downNow.Length) downNow[vk] = down;
            }
            return false;
        }
        if (down && !own)
        {
            // The hook sees the state just before this event. A fresh press after a release on
            // another desktop must not inherit a combination from before the switch.
            if (winDown == 0 || !held(winDown))
            {
                winDown = vk;
                both = held(Other(vk));
                combo = both || held(VK_SHIFT) || held(VK_CONTROL) || held(VK_MENU) || AnotherKeyHeld(held);
            }
            else if (vk != winDown) combo = both = true;
            return false;
        }
        if (up && both)
        {
            // A repeat of the remaining Win still belongs to the combination.
            both = false;
            winDown = Other(vk);
            return false;
        }
        if (!up || vk != winDown) return false;
        winDown = 0;
        return !own && !combo; // the other hook's replay only ends the matching press
    }

    /// An ordinary key held through a short Win press may not repeat at all. Check only keys still
    /// down, forgetting a missed release (e.g. during lock) before treating it as a combination.
    private bool AnotherKeyHeld(Func<uint, bool> held)
    {
        for (int i = Array.IndexOf(downNow, true); i >= 0; i = Array.IndexOf(downNow, true, i + 1))
        {
            if (held((uint)i)) return true;
            downNow[i] = false;
        }
        return false;
    }

    private static uint Other(uint vk) => vk == VK_LWIN ? VK_RWIN : VK_LWIN;
}
