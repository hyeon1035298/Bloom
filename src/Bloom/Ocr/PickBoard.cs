using System;
using System.Collections.Generic;
using Bloom.Native;

namespace Bloom.Ocr;

/// One pick of an area of the frozen screen, in physical pixels, shared by every monitor's overlay: each draws its own
/// part of it (AreaView), so a drag from one monitor onto another shows on both. Told what the pointer and the arrow
/// keys do, it says what is lit, being dragged or picked. A click picks the window under the pointer, a drag a free area.
/// With `stays` (화면 캡처) the area is not the end of it: its edges and corners can be pulled, the arrow keys move it, and
/// a drag that begins outside it picks another one.
internal sealed class PickBoard
{
    private readonly AreaTargets targets;
    private readonly ScreenRect screens;
    private readonly bool stays;
    private readonly Action<ScreenRect> picked;
    private Win32.POINT? from; // where the button went down
    private bool far; // the pointer went farther from there than the mouse slips in a click
    private AreaGrip grip; // what it took hold of; None: nothing, so a drag picks a free area
    private ScreenRect? held; // the area as it was then

    /// `picked` is told the area a click or a drag picked, unless it `stays`. With `laid` (a capture drawn on again) there
    /// is nothing to pick: that is the area, and it can't be changed.
    public PickBoard(AreaTargets targets, bool stays, Action<ScreenRect> picked, ScreenRect? laid = null)
    {
        (this.targets, this.stays, this.picked) = (targets, stays, picked);
        screens = AreaMath.Around(targets.Monitors);
        targets.Named += () =>
        {
            if (Stage is AreaStage.Choosing or AreaStage.Pressed) Changed?.Invoke();
        };
        if (laid is not { } area) return;
        Fixed = true;
        Settle(area);
    }

    public AreaStage Stage { get; private set; }

    /// The area dragged or picked; null while there is none yet.
    public ScreenRect? Area { get; private set; }

    /// What a click would pick; null until the pointer was seen.
    public AreaTarget? Lit { get; private set; }

    /// The lit window's name, or the whole monitor's; empty while a window's is being looked up.
    public string Name => Lit is { } lit ? targets.Name(lit) : "";

    /// The area is where a capture was taken from, and stays there.
    public bool Fixed { get; }

    /// The monitor whose overlay has the drawing and the bar once the area is picked.
    public ScreenRect Host { get; private set; }

    /// The drawing on the picked area, once its overlay made one.
    public DrawLayer? Drawing { get; set; }

    /// The button is down on the area or outside it.
    public bool Held => from is not null;

    /// The picked area was changed or drawn on, or a button of its bar pressed: what can be done is known by now.
    public bool Known { get; private set; }

    /// Something every overlay may have to show changed.
    public event Action? Changed;

    public void Know()
    {
        if (Known) return;
        Known = true;
        Changed?.Invoke();
    }

    /// The pointer is at (x, y), with the button down or not.
    public void Move(int x, int y)
    {
        if (from is not { } a)
        {
            if (Stage == AreaStage.Choosing) Point(x, y);
            return;
        }
        var at = new Win32.POINT { X = x, Y = y };
        far |= Went(a, at, 2);
        if (Stage is not (AreaStage.Dragging or AreaStage.Resizing))
        {
            if (grip == AreaGrip.None ? !Went(a, at) : (a.X, a.Y) == (x, y)) return;
            Stage = grip == AreaGrip.None ? AreaStage.Dragging : AreaStage.Resizing;
            Known |= held is not null;
        }
        var now = held is { } was && grip != AreaGrip.None ? AreaMath.Pull(was, grip, a, at, screens) : AreaMath.Between(a, at);
        if (now == Area) return;
        Area = now;
        Changed?.Invoke();
    }

    /// What the pointer at (x, y) lights: drawn again only when it is another window.
    private void Point(int x, int y)
    {
        var target = targets.At(x, y);
        if (target == Lit) return;
        Lit = target;
        Changed?.Invoke();
    }

    /// `b` is as far from `a` as Windows' own distance for a drag, or so many `times` as far. Both in physical pixels.
    private static bool Went(Win32.POINT a, Win32.POINT b, int times = 1) =>
        Math.Abs(b.X - a.X) >= times * Win32.GetSystemMetrics(SM_CXDRAG) || Math.Abs(b.Y - a.Y) >= times * Win32.GetSystemMetrics(SM_CYDRAG);

    private const int SM_CXDRAG = 68, SM_CYDRAG = 69;

    /// The button went down at (x, y), on none of the area's edges. False when that is not the pick's: inside the area,
    /// which is drawn on, or beside one that stays where it is.
    public bool Press(int x, int y)
    {
        if (Fixed || Held || (Stage == AreaStage.Settled && Area is { } area && area.Has(x, y))) return false;
        if (Stage == AreaStage.Choosing)
        {
            Point(x, y);
            Stage = AreaStage.Pressed;
        }
        Take(AreaGrip.None, x, y);
        Changed?.Invoke();
        return true;
    }

    /// The button went down on an edge or a corner of the picked area.
    public void Grab(AreaGrip grip, int x, int y)
    {
        if (!Fixed && !Held && Stage == AreaStage.Settled) Take(grip, x, y);
    }

    private void Take(AreaGrip grip, int x, int y)
    {
        this.grip = grip;
        from = new Win32.POINT { X = x, Y = y };
        far = false;
        held = Area;
    }

    /// The sides the pointer holds now: the opposite ones once the area turned over.
    public AreaGrip Grip => held is { } was && Area is { } now ? AreaMath.Turned(grip, was, now) : grip;

    /// The button came up at (x, y). A click picks what is lit, or does nothing once an area is picked; a drag that comes
    /// back to where it began picks nothing, and what was there before it stays.
    public void Release(int x, int y)
    {
        if (!Held) return;
        Move(x, y);
        from = null;
        switch (Stage)
        {
            case AreaStage.Pressed when Lit is { } lit:
                Settle(lit.Box);
                break;
            // the mouse slipped along a line, too far for Windows' click and too near for a drag anyone meant
            case AreaStage.Dragging when !far && held is null && Area is { IsEmpty: true } && Lit is { } lit:
                Settle(lit.Box);
                break;
            case AreaStage.Dragging when Area is null or { IsEmpty: true }:
                Area = held;
                Stage = held is null ? AreaStage.Choosing : AreaStage.Settled;
                if (held is null) Lit = targets.At(x, y);
                Changed?.Invoke();
                break;
            case AreaStage.Dragging or AreaStage.Resizing when Area is { } area:
                Settle(area);
                break;
        }
        (held, grip) = (null, AreaGrip.None);
    }

    /// An arrow key: the picked area moved by (dx, dy) pixels, never off the screens.
    public void Step(int dx, int dy)
    {
        if (Fixed || Held || Stage != AreaStage.Settled || Area is not { } area) return;
        var moved = AreaMath.Step(area, dx, dy, targets.Monitors);
        if (moved == area) return;
        Known = true;
        Settle(moved);
    }

    private void Settle(ScreenRect area)
    {
        if (!stays)
        {
            picked(area);
            return;
        }
        Area = area;
        Stage = AreaStage.Settled;
        Host = HostOf(area);
        Changed?.Invoke();
    }

    /// The monitor that holds the most of the area; the one with a drawing keeps it while the pulled or moved area is
    /// still on it. A new area elsewhere starts with nothing drawn.
    private ScreenRect HostOf(ScreenRect area)
    {
        bool same = held is null || grip != AreaGrip.None; // moved by a key, or pulled
        return same && Drawing is { Drawn: true } && AreaMath.Shared(area, Host) != default ? Host : AreaMath.MostOn(area, targets.Monitors);
    }

    /// The monitor that shows the area's label: the one its top left corner is on, or the one it is mostly on when that
    /// corner is on none (a gap between monitors of different sizes).
    public ScreenRect LabelMonitor(ScreenRect area)
    {
        foreach (var m in targets.Monitors)
            if (m.Has(area.X, area.Y)) return m;
        return AreaMath.MostOn(area, targets.Monitors);
    }
}
