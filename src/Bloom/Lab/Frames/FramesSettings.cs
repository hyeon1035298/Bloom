using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows.Media;

namespace Bloom.Lab;

/// What a frame is set to: the choices the AI's first draft and the controls share, kept in a session's Options (and,
/// as the first draft, under the "draft." prefix) and turned into FrameOptions to draw. A value that does not fit the
/// catalog is put right (Normalized) instead of failing: an old session still opens.
internal sealed record FramesSettings
{
    public const string Transparent = "transparent";
    public const string DraftPrefix = "draft.";

    /// The most space round the device, in percent of its width.
    public const int MaxPadding = 30;

    public const int DefaultPadding = 8;

    /// The output's width at 1x; 2x and 3x are multiples of it.
    public const int BaseWidth = 800;

    public const int MaxScale = 3;

    private const string KeyDevice = "device", KeyLandscape = "landscape", KeyBackground = "background", KeyPadding = "padding", KeyFit = "fit", KeyShadow = "shadow", KeyScale = "scale";
    private const string FitCover = "cover", FitContain = "contain";
    private const int HexLength = 6;

    public string Device { get; init; } = "iphone-17";

    public bool Landscape { get; init; }

    /// "transparent" or "#RRGGBB".
    public string Background { get; init; } = Transparent;

    /// Percent of the device's width.
    public int Padding { get; init; } = DefaultPadding;

    public FrameFitMode Fit { get; init; } = FrameFitMode.Cover;

    public bool Shadow { get; init; } = true;

    /// 1, 2 or 3 (times BaseWidth).
    public int Scale { get; init; } = 2;

    public DeviceSpec Spec => DeviceCatalog.Find(Device) ?? DeviceCatalog.All[0];

    /// Turned on its side: asked for and the device can.
    public bool Turned => Landscape && Spec.CanRotate;

    public int OutputWidth => BaseWidth * Scale;

    public bool IsTransparent => Background == Transparent;

    public Color? BackgroundColor => TryColour(Background, out var c) ? c : null;

    public FrameOptions ToOptions(int outputWidth) => new()
    {
        OutputWidth = outputWidth,
        Fit = Fit,
        Background = BackgroundColor,
        Padding = Padding / 100.0,
        Shadow = Shadow,
    };

    /// The same values with everything inside what the catalog and the controls allow.
    public FramesSettings Normalized()
    {
        string bg = TryColour(Background, out var c) ? Hex(c) : Transparent;
        return this with
        {
            Device = DeviceCatalog.Find(Device)?.Id ?? DeviceCatalog.All[0].Id,
            Landscape = Landscape && Spec.CanRotate,
            Background = bg,
            Padding = Math.Clamp(Padding, 0, MaxPadding),
            Scale = Math.Clamp(Scale, 1, MaxScale),
        };
    }

    /// These settings, an answer of the AI, with what was changed by hand while it worked: `asked` is what they were when it
    /// was asked, `now` what they are.
    public FramesSettings ByHand(FramesSettings asked, FramesSettings now) => this with
    {
        Device = now.Device != asked.Device ? now.Device : Device,
        Landscape = now.Landscape != asked.Landscape ? now.Landscape : Landscape,
        Background = now.Background != asked.Background ? now.Background : Background,
        Padding = now.Padding != asked.Padding ? now.Padding : Padding,
        Fit = now.Fit != asked.Fit ? now.Fit : Fit,
        Shadow = now.Shadow != asked.Shadow ? now.Shadow : Shadow,
        Scale = now.Scale != asked.Scale ? now.Scale : Scale,
    };

    /// The settings as the AI's answer has them (the keys of Assets\Lab\frames.md), for a follow-up's context.
    public string ToAnswerJson() =>
        $"{{\"device\":\"{Device}\",\"landscape\":{Bool(Turned)},\"background\":\"{Background}\",\"padding\":{Padding.ToString(CultureInfo.InvariantCulture)},\"fit\":\"{FitName(Fit)}\",\"shadow\":{Bool(Shadow)}}}";

    /// A line saying the settings, such as "iPhone 17, 세로, 배경 #EEF1F6, 여백 8%" (the orientation only where the device turns).
    public string Describe()
    {
        var parts = new List<string> { Spec.Label };
        if (Spec.CanRotate) parts.Add(Turned ? Tr("가로", "landscape") : Tr("세로", "portrait"));
        parts.Add(IsTransparent ? Tr("배경 투명", "transparent background") : Tr($"배경 {Background}", $"background {Background}"));
        parts.Add(Tr($"여백 {Padding}%", $"padding {Padding}%"));
        return string.Join(", ", parts);
    }

    /// Writes every value into `options` (keys under `prefix`).
    public void Write(IDictionary<string, string> options, string prefix = "")
    {
        var s = Normalized();
        options[prefix + KeyDevice] = s.Device;
        options[prefix + KeyLandscape] = Bool(s.Landscape);
        options[prefix + KeyBackground] = s.Background;
        options[prefix + KeyPadding] = s.Padding.ToString(CultureInfo.InvariantCulture);
        options[prefix + KeyFit] = FitName(s.Fit);
        options[prefix + KeyShadow] = Bool(s.Shadow);
        options[prefix + KeyScale] = s.Scale.ToString(CultureInfo.InvariantCulture);
    }

    /// The settings kept under `prefix`; a missing or unreadable value is the default's.
    public static FramesSettings Read(IReadOnlyDictionary<string, string> options, string prefix = "")
    {
        string? Get(string key) => options.TryGetValue(prefix + key, out var v) ? v : null;
        int Int(string key, int fallback) => int.TryParse(Get(key), NumberStyles.Integer, CultureInfo.InvariantCulture, out int n) ? n : fallback;
        var d = new FramesSettings();
        return new FramesSettings
        {
            Device = Get(KeyDevice) ?? d.Device,
            Landscape = Get(KeyLandscape) == "true",
            Background = Get(KeyBackground) ?? d.Background,
            Padding = Int(KeyPadding, d.Padding),
            Fit = Get(KeyFit) == FitContain ? FrameFitMode.Contain : FrameFitMode.Cover,
            Shadow = Get(KeyShadow) != "false",
            Scale = Int(KeyScale, d.Scale),
        }.Normalized();
    }

    /// Whether the options hold a draft (the AI's first answer).
    public static bool HasDraft(IReadOnlyDictionary<string, string> options) => options.ContainsKey(DraftPrefix + KeyDevice);

    /// "#RRGGBB" (the # may be left out) → its colour.
    public static bool TryColour(string? text, out Color colour)
    {
        colour = default;
        string t = (text ?? "").Trim().TrimStart('#');
        if (t.Length != HexLength || !t.All(Uri.IsHexDigit)) return false;
        uint v = Convert.ToUInt32(t, 16);
        colour = Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v);
        return true;
    }

    public static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

    public static string FitName(FrameFitMode fit) => fit == FrameFitMode.Contain ? FitContain : FitCover;

    public static bool TryFit(string? name, out FrameFitMode fit)
    {
        fit = FrameFitMode.Cover;
        switch (name?.Trim().ToLowerInvariant())
        {
            case FitCover:
                return true;
            case FitContain:
                fit = FrameFitMode.Contain;
                return true;
            default:
                return false;
        }
    }

    private static string Bool(bool b) => b ? "true" : "false";
}
