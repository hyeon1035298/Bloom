using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Bloom.Native;
using static Bloom.Ui.CompositionCalls;

namespace Bloom.Ui;

/// DirectComposition over the launcher's own window. The source is a cloaked layered window, never another
/// picture of the desktop. DWM can move its premultiplied pixels without a Direct3D device in this process.
internal sealed unsafe class MotionSurface : IDisposable
{
    private static readonly Guid Device = new("C37EA93A-E7AA-450D-B16F-9746CB0407F3");
    private const uint Layered = 0x80000, Transparent = 0x20, NoActivate = 0x08000000;
    private const uint Child = 0x40000000, Popup = 0x80000000, ToolWindow = 0x80, Disabled = 0x08000000;
    private const uint Alpha = 2, Premultiplied = 0x01FF0000;
    private readonly List<nint> held = new();
    private nint device, target, owner, source;

    public bool Valid
    {
        get
        {
            int valid = 0;
            return device != 0 && ((delegate* unmanaged[Stdcall]<nint, int*, int>)WinRt.Slot(device, 26))(device, &valid) >= 0 && valid != 0;
        }
    }

    public void Attach(nint hwnd)
    {
        WinRt.Check(DCompositionCreateDevice2(0, in Device, out device));
        nint layer;
        WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint, int, nint*, int>)WinRt.Slot(device, 6))(device, hwnd, 1, &layer));
        target = layer;
        owner = hwnd;
    }

    /// UpdateLayeredWindow copies the bitmap. Neither the DIB nor WPF's picture has to live for the animation.
    private void Copy(BitmapSource picture)
    {
        int width = picture.PixelWidth, height = picture.PixelHeight;
        if (!Win32.GetWindowRect(owner, out var bounds)) throw new InvalidOperationException("Motion bounds");
        bool owned = width > bounds.Right - bounds.Left || height > bounds.Bottom - bounds.Top;
        source = CreateWindowEx(Layered | Transparent | NoActivate | ToolWindow, "STATIC", null, (owned ? Popup : Child) | Disabled,
            owned ? bounds.Left : 0, owned ? bounds.Top : 0, 1, 1, owner, 0, Win32.GetModuleHandle(null), 0);
        if (source == 0) throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        int on = 1;
        WinRt.Check(Win32.DwmSetWindowAttribute(source, Win32.DWMWA_CLOAK, ref on, sizeof(int)));
        var info = new Win32.BITMAPINFOHEADER
        {
            biSize = sizeof(Win32.BITMAPINFOHEADER),
            biWidth = width,
            biHeight = -height,
            biPlanes = 1,
            biBitCount = 32,
        };
        nint dc = Win32.CreateCompatibleDC(0);
        nint bitmap = Win32.CreateDIBSection(dc, ref info, 0, out nint bits, 0, 0);
        nint before = 0;
        try
        {
            if (dc == 0 || bitmap == 0 || bits == 0) throw new InvalidOperationException("Motion bitmap");
            picture.CopyPixels(Int32Rect.Empty, bits, width * height * 4, width * 4);
            before = Win32.SelectObject(dc, bitmap);
            var size = new Win32.POINT { X = width, Y = height };
            Win32.POINT origin = default;
            uint blend = Premultiplied;
            if (before == 0 || !UpdateLayeredWindow(source, 0, null, &size, dc, &origin, 0, &blend, Alpha))
                throw new System.ComponentModel.Win32Exception(Marshal.GetLastPInvokeError());
        }
        finally
        {
            if (before != 0) Win32.SelectObject(dc, before);
            if (bitmap != 0) Win32.DeleteObject(bitmap);
            if (dc != 0) Win32.DeleteDC(dc);
        }
        if (!Win32.SetWindowPos(source, 0, 0, 0, 0, 0, Win32.SWP_NOMOVE | Win32.SWP_NOSIZE | Win32.SWP_NOZORDER |
            Win32.SWP_NOACTIVATE | Win32.SWP_SHOWWINDOW) || !Win32.Cloaked(source)
            || !Win32.GetWindowRect(source, out var actual) || actual.Right - actual.Left != width || actual.Bottom - actual.Top != height)
            throw new InvalidOperationException("Motion window");
    }

    // The SDK's dcomp.h, with the animation overload before the scalar in each vtable.
    private nint New(int slot)
    {
        nint value;
        WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint*, int>)WinRt.Slot(device, slot))(device, &value));
        return WinRt.Keep(held, value);
    }

    public void Show(BitmapSource picture, Rect at, Rect clip, double seconds, Matrix pose, Point? corner, double scale)
    {
        Copy(picture);
        nint root = New(7); // CreateVisual
        nint image = WinRt.Keep(held, Out(device, 11, source)); // CreateSurfaceFromHwnd
        nint moving = Sprite(image, at);
        if (corner is { } pivot)
        {
            nint grow = New(13); // CreateScaleTransform
            nint animation = Ease(pose.M11 - 1, 1, seconds);
            Put(grow, 3, animation);
            Put(grow, 5, animation);
            Float(grow, 8, (float)(pivot.X - at.Left));
            Float(grow, 10, (float)(pivot.Y - at.Top));
            Put(moving, 7, grow);
        }
        else if (pose.OffsetY != 0) Put(moving, 5, Ease(pose.OffsetY * scale, at.Top, seconds));
        else Put(moving, 3, Ease(pose.OffsetX * scale, at.Left, seconds));
        var bounds = new System.Numerics.Vector4((float)clip.Left, (float)clip.Top, (float)clip.Right, (float)clip.Bottom);
        WinRt.Check(((delegate* unmanaged[Stdcall]<nint, System.Numerics.Vector4*, int>)WinRt.Slot(root, 14))(root, &bounds));
        Add(root, moving);
        Put(target, 3, root);
        Commit();
        WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int>)WinRt.Slot(device, 4))(device)); // WaitForCommitCompletion
        WinRt.ReleaseAll(held);
    }

    private nint Sprite(nint image, Rect at)
    {
        nint moving = New(7);
        Put(moving, 15, image); // SetContent
        Float(moving, 4, (float)at.Left);
        Float(moving, 6, (float)at.Top);
        return moving;
    }

    private static void Add(nint parent, nint visual) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<nint, nint, int, nint, int>)WinRt.Slot(parent, 16))(parent, visual, 1, 0));

    // Motion.Out, as the offset still to go.
    private nint Ease(double from, double to, double seconds)
    {
        nint animation = New(25);
        double rate = from / seconds;
        Cubic(animation, 0, to + from, -3 * rate, 3 * rate / seconds, -rate / (seconds * seconds));
        End(animation, seconds, to);
        return animation;
    }

    private static void Cubic(nint animation, double start, double a, double b, double c, double d) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<nint, double, float, float, float, float, int>)WinRt.Slot(animation, 5))(
            animation, start, (float)a, (float)b, (float)c, (float)d));

    private static void End(nint animation, double seconds, double value) =>
        WinRt.Check(((delegate* unmanaged[Stdcall]<nint, double, float, int>)WinRt.Slot(animation, 8))(animation, seconds, (float)value));

    private void Commit() => WinRt.Check(((delegate* unmanaged[Stdcall]<nint, int>)WinRt.Slot(device, 3))(device));

    public void Dispose()
    {
        if (target != 0)
        {
            _ = ((delegate* unmanaged[Stdcall]<nint, nint, int>)WinRt.Slot(target, 3))(target, 0);
            _ = ((delegate* unmanaged[Stdcall]<nint, int>)WinRt.Slot(device, 3))(device);
            Marshal.Release(target);
            target = 0;
        }
        WinRt.ReleaseAll(held);
        if (device != 0) Marshal.Release(device);
        device = 0;
        if (source != 0) DestroyWindow(source);
        source = 0;
    }

    [DllImport("dcomp.dll")] private static extern int DCompositionCreateDevice2(nint renderer, in Guid iid, out nint result);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern nint CreateWindowEx(uint ex, string cls, string? name, uint style, int x, int y, int w, int h, nint parent, nint menu, nint inst, nint param);
    [DllImport("user32.dll")] private static extern bool DestroyWindow(nint hwnd);
    [DllImport("user32.dll", SetLastError = true)]
    private static extern bool UpdateLayeredWindow(nint hwnd, nint screen, Win32.POINT* at, Win32.POINT* size, nint dc, Win32.POINT* source, uint key, uint* blend, uint flags);
}
