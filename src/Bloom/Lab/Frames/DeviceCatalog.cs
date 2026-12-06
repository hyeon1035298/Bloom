using System;
using System.Collections.Generic;
using System.Linq;

namespace Bloom.Lab;

/// The devices a picture can be framed in, from the device-frames skill's tables (screens in points; case, display,
/// corner profiles and buttons in millimetres; laptop, monitor and browser proportions in points). Device names are
/// plain names, no logos; iPhone Duo and MacBook Neo are not offered.
internal static class DeviceCatalog
{
    public const string BrowserId = "browser";

    private const double PhoneButtonProtrusion = 0.45;
    private const double TabletButtonProtrusion = 0.4;
    private const double PhoneGlassInset = 0.8;
    private const double TabletGlassInset = 1.0;
    private const double WatchGlassInset = 1.0;
    private const double TabletCameraDot = 2.4;
    private const double WatchCaseTangentMm46 = 20.14;
    private const double WatchCaseTangentMm42 = 18.48;
    private const double WatchCrownLength = 7;
    private const double WatchCrownProtrusion = 2.27;
    private const double WatchCrownOffset46 = 8.26;
    private const double WatchCrownOffset42 = 8.23;
    private const double TabletTopButtonFromRight = 20.01;
    private const double TabletTopButtonLength = 12.06;

    // Browser window: the viewport is the "screen"; the chrome above it is drawn by BrowserFrameDesign.
    private const double BrowserViewportWidth = 1280;
    private const double BrowserViewportHeight = 720;

    public static IReadOnlyList<DeviceSpec> All { get; } = Build();

    public static DeviceSpec? Find(string id) => All.FirstOrDefault(d => d.Id == id);

    private static List<DeviceSpec> Build()
    {
        var iPhone17Corner = FrameCorner.Measured(19.23, 0, 14.53, 0.02, 9.87, 0.48, 5.56, 2.26, 2.26, 5.56, 0.48, 9.87, 0.02, 14.53, 0, 19.23);
        var iPhoneAirCorner = FrameCorner.MeasuredHalf(19.36, 0, 13.85, 0.04, 8.43, 0.91, 3.78, 3.78);
        var iPhone18Corner = FrameCorner.MeasuredHalf(19.43, 0, 13.9, 0.04, 8.46, 0.92, 3.8, 3.8);
        var iPadCaseCorner = FrameCorner.MeasuredHalf(15.9, 0, 14.28, 0.02, 13.27, 0.1, 11.77, 0.3, 10.48, 0.6, 9.16, 1, 7.68, 1.6, 6.38, 2.4, 5.01, 3.4, 4.85, 4.85);
        var iPadScreenCorner = FrameCorner.MeasuredHalf(5.6, 0, 5.04, 0.02, 4.5, 0.1, 3.64, 0.3, 2.87, 0.6, 2.11, 1, 1.49, 1.49);

        var buttons17 = PhoneButtons(34.08, 48.23, 62.43, 55.32, 17.7);
        var buttonsAir = PhoneButtons(34.08, 48.23, 62.43, 55.33, 17.8);
        var buttons18 = PhoneButtons(34.28, 48.43, 62.63, 55.53, 17.7);

        return
        [
            Phone("iphone-17", "iPhone 17", 402, 874, new DeviceHandheld(71.45, 149.61, 66.57, 144.79, iPhone17Corner, null, PhoneGlassInset,
                new DeviceCutout(35.725, 7.79, 20.74, 6.07, true), buttons17, DeviceFinish.Graphite)),
            Phone("iphone-air", "iPhone Air", 420, 912, new DeviceHandheld(74.70, 156.18, 69.55, 151.03, iPhoneAirCorner, null, PhoneGlassInset,
                new DeviceCutout(37.35, 8.0, 20.76, 6.07, true), buttonsAir, DeviceFinish.Graphite)),
            Phone("iphone-18-pro", "iPhone 18 Pro", 402, 874, new DeviceHandheld(71.85, 150.01, 66.57, 144.73, iPhone18Corner, null, PhoneGlassInset,
                new DeviceCutout(35.925, 7.99, 15.66, 6.07, true), buttons18, DeviceFinish.Graphite)),
            Phone("iphone-18-pro-max", "iPhone 18 Pro Max", 440, 956, new DeviceHandheld(77.98, 163.43, 72.86, 158.31, iPhone18Corner, null, PhoneGlassInset,
                new DeviceCutout(38.99, 7.91, 15.68, 6.07, true), buttons18, DeviceFinish.Graphite)),
            Tablet("ipad-pro-11", "iPad Pro 11-inch", 834, 1210, 177.51, 249.70, 160.13, 232.32, iPadCaseCorner, iPadScreenCorner, [19.33, 31.39], 10.06),
            Tablet("ipad-pro-13", "iPad Pro 13-inch", 1032, 1376, 215.53, 281.58, 199.14, 265.19, iPadCaseCorner, iPadScreenCorner, [19.33, 31.39], 10.06),
            Laptop("macbook-pro-14", "MacBook Pro 14-inch", 1512, 982, new DeviceLaptop(16, 16, 22, 4, 24, 12, 0, new DeviceNotch(196, 32, 0, 10, 3.5), 50, 38, DeviceFinish.Silver)),
            Laptop("macbook-pro-16", "MacBook Pro 16-inch", 1736, 1133, new DeviceLaptop(14, 14, 18, 4, 30, 24, 24, new DeviceNotch(56, 27, 14, 13.5, 5), 55, 38, DeviceFinish.Silver)),
            new DeviceSpec("studio-display", "Studio Display", DeviceKind.Monitor, 2560, 1440)
            {
                Monitor = new DeviceMonitor(57, 3, 18, 3, 655, 498, 62, 340, 6, DeviceFinish.Silver),
            },
            Watch("watch-46", "Apple Watch 46 mm", 208, 248, 40.28, 46.38, 32.45, 38.69, WatchCaseTangentMm46, WatchCrownOffset46),
            Watch("watch-42", "Apple Watch 42 mm", 187, 223, 36.95, 42.57, 29.17, 34.79, WatchCaseTangentMm42, WatchCrownOffset42),
            new DeviceSpec(BrowserId, "Browser window", DeviceKind.Browser, BrowserViewportWidth, BrowserViewportHeight) { KoName = "브라우저 창" },
        ];
    }

    private static DeviceSpec Phone(string id, string name, double w, double h, DeviceHandheld hardware) =>
        new(id, name, DeviceKind.Phone, w, h) { Handheld = hardware };

    private static DeviceSpec Laptop(string id, string name, double w, double h, DeviceLaptop hardware) =>
        new(id, name, DeviceKind.Laptop, w, h) { Laptop = hardware };

    /// Left: action button, volume up and down; right: power.
    private static List<DeviceButton> PhoneButtons(double left1, double left2, double left3, double right, double rightLength) =>
    [
        new(DeviceButtonSide.Left, left1, 6.9, PhoneButtonProtrusion),
        new(DeviceButtonSide.Left, left2, 11.2, PhoneButtonProtrusion),
        new(DeviceButtonSide.Left, left3, 11.2, PhoneButtonProtrusion),
        new(DeviceButtonSide.Right, right, rightLength, PhoneButtonProtrusion),
    ];

    /// The camera sits in the long bezel on the right in portrait (top once turned on its side), beside the volume keys.
    private static DeviceSpec Tablet(string id, string name, double w, double h, double caseW, double caseH, double activeW, double activeH,
        FrameCorner caseCorner, FrameCorner screenCorner, double[] rightCentres, double rightLength)
    {
        var buttons = rightCentres.Select(c => new DeviceButton(DeviceButtonSide.Right, c, rightLength, TabletButtonProtrusion)).ToList();
        buttons.Add(new DeviceButton(DeviceButtonSide.Top, caseW - TabletTopButtonFromRight, TabletTopButtonLength, TabletButtonProtrusion));
        double bezel = (caseW - activeW) / 2;
        var camera = new DeviceCutout(caseW - bezel / 2, caseH / 2, TabletCameraDot, TabletCameraDot);
        return new DeviceSpec(id, name, DeviceKind.Tablet, w, h)
        {
            Handheld = new DeviceHandheld(caseW, caseH, activeW, activeH, caseCorner, screenCorner, TabletGlassInset, camera, buttons, DeviceFinish.Silver),
        };
    }

    private static DeviceSpec Watch(string id, string name, double w, double h, double caseW, double caseH, double activeW, double activeH, double tangent, double crownOffset)
    {
        var crown = new DeviceButton(DeviceButtonSide.Right, caseH / 2 - crownOffset, WatchCrownLength, WatchCrownProtrusion, true);
        return new DeviceSpec(id, name, DeviceKind.Watch, w, h)
        {
            Handheld = new DeviceHandheld(caseW, caseH, activeW, activeH, FrameCorner.Squircle(Math.Min(tangent, caseW / 2)), null, WatchGlassInset, null, [crown], DeviceFinish.Graphite),
        };
    }
}
