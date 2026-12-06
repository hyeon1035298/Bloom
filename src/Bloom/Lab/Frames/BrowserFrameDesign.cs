using System;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace Bloom.Lab;

/// A generic browser window with no brand: a tab strip and a toolbar with an address bar above the viewport (the
/// "screen"), light or dark. The chrome is drawn in points on the viewport's own scale.
internal sealed class BrowserFrameDesign : FrameDesign
{
    private const double TabStripHeight = 40;
    private const double ToolbarHeight = 48;
    private const double WindowCorner = 12;
    private const double TabLeft = 88;
    private const double TabTop = 7;
    private const double TabWidth = 230;
    private const double TabCorner = 9;
    private const double DotRadius = 6;
    private const double DotFirstX = 22;
    private const double DotStep = 20;
    private const double AddressLeft = 130;
    private const double AddressRightMargin = 64;
    private const double AddressTop = 8;
    private const double AddressHeight = 32;
    private const double TextSize = 12.5;
    private const double IconStroke = 1.5;
    private const double BorderStroke = 1;

    private static readonly FontFamily Font = new("Segoe UI, Malgun Gothic, Yu Gothic UI, Microsoft YaHei UI");

    private readonly double width;
    private readonly double chrome;
    private readonly Geometry window;

    public BrowserFrameDesign(DeviceSpec spec)
    {
        width = spec.ScreenWidth;
        chrome = TabStripHeight + ToolbarHeight;
        window = FrameOutline.ToGeometry(FrameOutline.RoundedRect(new Rect(0, 0, width, chrome + spec.ScreenHeight), FrameCorner.Round(WindowCorner)));
        Screen = new Rect(0, chrome, width, spec.ScreenHeight);
        ScreenOutline = FrameOutline.ToGeometry(FrameOutline.RoundedRect(Screen, FrameCorner.Square, FrameCorner.Round(WindowCorner)));
        Silhouette = window;
    }

    public override Rect Screen { get; }

    public override Geometry ScreenOutline { get; }

    public override Geometry Silhouette { get; }

    /// The tones of one theme.
    private sealed record Tones(Color Strip, Color Toolbar, Color Address, Color Text, Color Muted, Color Border)
    {
        public static Tones Light { get; } = new(Rgb(0xDD, 0xDF, 0xE4), Rgb(0xF5, 0xF6, 0xF8), Rgb(0xE6, 0xE8, 0xEC), Rgb(0x2E, 0x30, 0x36), Rgb(0x80, 0x83, 0x8C), Color.FromArgb(60, 0, 0, 0));

        public static Tones Dark { get; } = new(Rgb(0x16, 0x17, 0x1A), Rgb(0x26, 0x27, 0x2B), Rgb(0x18, 0x19, 0x1C), Rgb(0xE3, 0xE4, 0xE8), Rgb(0x8C, 0x8F, 0x98), Color.FromArgb(70, 255, 255, 255));

        private static Color Rgb(byte r, byte g, byte b) => Color.FromRgb(r, g, b);
    }

    public override void DrawBody(DrawingContext dc, FrameOptions options)
    {
        var t = options.Dark ? Tones.Dark : Tones.Light;
        dc.PushClip(window);
        dc.DrawRectangle(FramePaint.Solid(t.Strip), null, new Rect(0, 0, width, TabStripHeight));
        dc.DrawRectangle(FramePaint.Solid(t.Toolbar), null, new Rect(0, TabStripHeight, width, ToolbarHeight));
        dc.Pop();

        double midStrip = TabStripHeight / 2;
        var dot = FramePaint.Solid(FramePaint.Lerp(t.Strip, t.Text, 0.22));
        for (int i = 0; i < 3; i++) dc.DrawEllipse(dot, null, new Point(DotFirstX + i * DotStep, midStrip), DotRadius, DotRadius);

        var tab = new Rect(TabLeft, TabTop, TabWidth, TabStripHeight - TabTop);
        dc.DrawGeometry(FramePaint.Solid(t.Toolbar), null, FrameOutline.ToGeometry(FrameOutline.RoundedRect(tab, FrameCorner.Round(TabCorner), FrameCorner.Square)));
        dc.DrawEllipse(FramePaint.Solid(t.Muted), null, new Point(tab.Left + 17, midStrip + 2), 5.5, 5.5);
        string title = options.BrowserTitle ?? Tr("새 탭", "New tab");
        DrawText(dc, title, t.Text, new Point(tab.Left + 31, midStrip + 2 - 8), TabWidth - 31 - 34);
        var icon = FramePaint.Line(t.Muted, IconStroke);
        double closeX = tab.Right - 18, closeY = midStrip + 2;
        dc.DrawLine(icon, new Point(closeX - 4, closeY - 4), new Point(closeX + 4, closeY + 4));
        dc.DrawLine(icon, new Point(closeX - 4, closeY + 4), new Point(closeX + 4, closeY - 4));
        double plusX = tab.Right + 24;
        dc.DrawLine(icon, new Point(plusX - 6, midStrip + 2), new Point(plusX + 6, midStrip + 2));
        dc.DrawLine(icon, new Point(plusX, midStrip - 4), new Point(plusX, midStrip + 8));

        double mid = TabStripHeight + ToolbarHeight / 2;
        dc.DrawLine(icon, new Point(33, mid - 7), new Point(27, mid));
        dc.DrawLine(icon, new Point(27, mid), new Point(33, mid + 7));
        dc.DrawLine(icon, new Point(57, mid - 7), new Point(63, mid));
        dc.DrawLine(icon, new Point(63, mid), new Point(57, mid + 7));
        dc.DrawEllipse(null, icon, new Point(96, mid), 7, 7);

        var address = new Rect(AddressLeft, TabStripHeight + AddressTop, width - AddressLeft - AddressRightMargin, AddressHeight);
        dc.DrawRoundedRectangle(FramePaint.Solid(t.Address), null, address, AddressHeight / 2, AddressHeight / 2);
        bool placeholder = string.IsNullOrEmpty(options.BrowserAddress);
        string url = placeholder ? Tr("검색하거나 주소를 입력하세요", "Search or enter address") : options.BrowserAddress!;
        DrawText(dc, url, placeholder ? t.Muted : t.Text, new Point(address.Left + 18, address.Top + (AddressHeight - TextSize * 1.35) / 2), address.Width - 36);

        double menuX = width - 30;
        for (int i = -1; i <= 1; i++) dc.DrawEllipse(FramePaint.Solid(t.Muted), null, new Point(menuX, mid + i * 7), 2, 2);
    }

    public override void DrawCutouts(DrawingContext dc, FrameOptions options)
    {
        var t = options.Dark ? Tones.Dark : Tones.Light;
        dc.DrawLine(FramePaint.Line(FramePaint.WithAlpha(t.Border, 0.6), BorderStroke), new Point(0, chrome), new Point(width, chrome));
        dc.DrawGeometry(null, FramePaint.Line(t.Border, BorderStroke), window);
    }

    private static void DrawText(DrawingContext dc, string text, Color color, Point at, double maxWidth)
    {
        var ft = new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface(Font, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal),
            TextSize, FramePaint.Solid(color), 1.0)
        {
            MaxTextWidth = Math.Max(1, maxWidth),
            MaxLineCount = 1,
            Trimming = TextTrimming.CharacterEllipsis,
        };
        dc.DrawText(ft, at);
    }
}
