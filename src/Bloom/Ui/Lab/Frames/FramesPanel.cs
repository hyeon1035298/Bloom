using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Device Frames' right column: how the capture lies in the device, what is behind it, its shadow and the size it is
/// taken out at, each changed here; the AI's first draft to go back to (or to ask for again); 복사 and PNG 저장 at the
/// foot.
internal sealed class FramesPanel
{
    private const string Portrait = "portrait", Landscape = "landscape", Clear = "clear", Solid = "solid", Cover = "cover", Contain = "contain";
    private const string DefaultSolid = "#EEF1F6";
    private const double PaddingWide = 72, Dot = 16, Ring = 2, Air = 2, SameOpacity = 0.45;

    private static (string Hex, string Name)[] Presets =>
    [
        (DefaultSolid, Tr("밝은 회색", "Light Gray")), ("#F6EFEA", Tr("베이지", "Beige")),
        ("#EAF3EE", Tr("민트", "Mint")), ("#F3EAF2", Tr("라벤더", "Lavender")),
        ("#DDE3EE", Tr("스카이", "Sky")), ("#2B2D36", Tr("짙은 회색", "Dark Gray")),
        ("#FF7A9E", Tr("분홍", "Pink")), ("#7AA7FF", Tr("파랑", "Blue")),
    ];

    private readonly StudioProps page;
    private readonly Segmented orientation, background, fit, scale;
    private readonly Switch shadow = new(true);
    private readonly TextBlock crop = StudioProps.Words("", faint: true), size = Theme.T("", TextSize.Row, Theme.P.Text, Theme.Regular);
    private readonly StudioField padding, colour;
    private readonly UIElement orientationLine, colourLine;
    private readonly UniformGrid presetLine;
    private readonly InvokeBorder shadowLine;
    private readonly UIElement[] place, ground, effect, export, foot;
    private readonly SmoothBorder back;
    private FramesSettings settings = new();
    private string lastSolid = DefaultSolid;
    private Action? draftKey;

    /// A setting was changed here: the new ones.
    public event Action<FramesSettings>? Changed;

    /// The eyedropper is asked for, for the background.
    public event Action? DropWanted;

    public event Action? CopyClicked, SaveClicked;

    public FramesPanel(StudioProps page)
    {
        this.page = page;
        orientation = Choice([(Portrait, Tr("세로", "Portrait")), (Landscape, Tr("가로", "Landscape"))], v => settings with { Landscape = v == Landscape });
        fit = Choice([(Cover, Tr("채우기", "Fill")), (Contain, Tr("전체", "Whole"))], v => settings with { Fit = v == Contain ? FrameFitMode.Contain : FrameFitMode.Cover });
        background = Choice([(Clear, Tr("투명", "Transparent")), (Solid, Tr("단색", "Solid"))], v => settings with { Background = v == Solid ? lastSolid : FramesSettings.Transparent });
        scale = Choice([("1", "1x"), ("2", "2x"), ("3", "3x")], v => settings with { Scale = int.Parse(v, CultureInfo.InvariantCulture) });
        string paddingName = Tr("여백", "Padding");
        padding = new StudioField(null, "", text =>
        {
            if (!int.TryParse(text.TrimEnd('%', ' '), NumberStyles.Integer, CultureInfo.InvariantCulture, out int percent)) return false;
            Apply(settings with { Padding = percent });
            return false; // the field shows what was taken, kept inside its limits
        }, name: paddingName)
        { Width = PaddingWide };
        colour = StudioColour.Field("", hex => Apply(settings with { Background = hex }));

        orientationLine = StudioProps.Line(Tr("방향", "Orientation"), orientation);
        place =
        [
            orientationLine, StudioProps.Line(Tr("맞춤", "Fit"), fit), crop,
            StudioProps.Line(paddingName, padding, Tr($"기기 바깥 여백, 기기 너비의 0~{FramesSettings.MaxPadding}%", $"The room round the device, 0 to {FramesSettings.MaxPadding}% of its width")),
        ];
        colourLine = WithDropper();
        presetLine = PresetDots();
        ground = [StudioProps.Line(Tr("바탕", "Type"), background), colourLine, presetLine];
        string label = Tr("그림자", "Shadow");
        shadowLine = Press(label, StudioProps.Line(label, shadow), () => Apply(settings with { Shadow = !settings.Shadow }));
        shadowLine.IsOn = () => shadow.On;
        effect = [shadowLine];
        var taken = new DockPanel { MinHeight = 32 };
        DockPanel.SetDock(scale, Dock.Right);
        taken.Children.Add(scale);
        taken.Children.Add(size);
        export = [taken];
        back = Quiet(G.Undo, Tr("AI 첫 안으로 되돌리기", "Back to the AI's first draft"), () => draftKey?.Invoke());
        ToolTipService.SetShowOnDisabled(back, true);
        foot =
        [
            StudioProps.Two(
                StudioLook.Big(G.Copy, Tr("복사", "Copy"), () => CopyClicked?.Invoke(), main: false),
                StudioLook.Big(G.Save, Tr("PNG 저장", "Save PNG"), () => SaveClicked?.Invoke())),
        ];
    }

    /// The page over these settings; Follow keeps it so. `draft`: the AI's first one, with its reason; without it `why`
    /// it is missing, and `again` asks for it once more.
    public void Show(FramesSettings s, FramesSettings? draft, string? reason, string? why, Action<FramesSettings> restore, Action again)
    {
        page.Clear();
        page.Section(Tr("배치", "Placement"), null, place);
        page.Section(Tr("배경", "Background"), null, ground);
        page.Section(Tr("효과", "Effect"), null, effect);
        page.Section(Tr("내보내기", "Export"), null, export);
        if (draft is not null)
        {
            draftKey = () => restore(draft);
            back.ToolTip = draft.Describe() + (reason is { Length: > 0 } ? "\n" + reason : "");
            back.Tag = draft;
            page.Section(null, null, back);
        }
        else
        {
            back.Tag = null;
            var ask = StudioLook.Button(G.Refresh, Tr("다시 받기", "Ask again"), again);
            ask.HorizontalAlignment = HorizontalAlignment.Left;
            ask.Margin = new Thickness(0, 10, 0, 0);
            page.Section(Tr("AI 첫 안", "The AI's first draft"), null, StudioProps.Selectable(Tr("첫 안이 없습니다.", "There is no first draft.") + (why is { Length: > 0 } ? "\n" + why : "")), ask);
        }
        page.Foot(foot);
        Follow(s);
    }

    /// Every control as `s` has it; nothing is raised.
    public void Follow(FramesSettings s)
    {
        var before = settings;
        settings = s.Normalized();
        if (!settings.IsTransparent) lastSolid = settings.Background;
        page.Title(settings.Spec.Label);
        orientation.Set(settings.Turned ? Landscape : Portrait);
        orientationLine.Visibility = Shown(settings.Spec.CanRotate);
        fit.Set(settings.Fit == FrameFitMode.Contain ? Contain : Cover);
        padding.Value = settings.Padding.ToString(CultureInfo.InvariantCulture) + "%";
        background.Set(settings.IsTransparent ? Clear : Solid);
        colourLine.Visibility = presetLine.Visibility = Shown(!settings.IsTransparent);
        colour.Value = lastSolid;
        foreach (InvokeBorder dot in presetLine.Children)
        {
            bool on = dot.IsOn?.Invoke() == true;
            dot.BorderBrush = on ? Theme.P.Text : Brushes.Transparent;
            if (dot.Tag is string hex && on != (before.Background == hex)) InvokeBorder.Toggled(dot, on);
        }
        shadow.On = settings.Shadow;
        if (before.Shadow != settings.Shadow) InvokeBorder.Toggled(shadowLine, shadow.On);
        scale.Set(settings.Scale.ToString(CultureInfo.InvariantCulture));
        size.Text = FramesExport.SizeText(settings);
        back.IsEnabled = back.Tag is FramesSettings draft && (draft with { Scale = settings.Scale }) != settings;
        back.Opacity = back.IsEnabled ? 1 : SameOpacity;
    }

    /// How much of the capture the screen cuts off, said under 맞춤 when it is any.
    public void SayCrop(double share)
    {
        int percent = (int)Math.Round(share * 100);
        crop.Text = percent > 0 ? Tr($"이미지가 {percent}% 잘립니다", $"{percent}% of the picture is cropped") : "";
        crop.Visibility = Shown(percent > 0);
    }

    /// The screen goes and is no longer told anything: the theme's brushes can keep the switch, and what it tells, in
    /// memory.
    public void Let()
    {
        Changed = null;
        DropWanted = CopyClicked = SaveClicked = draftKey = null;
        page.Clear();
    }

    private static Visibility Shown(bool on) => on ? Visibility.Visible : Visibility.Collapsed;

    private void Apply(FramesSettings next)
    {
        Follow(next);
        Changed?.Invoke(settings);
    }

    private Segmented Choice((string, string)[] options, Func<string, FramesSettings> next)
    {
        var s = new Segmented(options, options[0].Item1);
        s.TakeKeyboard(arrows: true);
        s.Picked += v => Apply(next(v));
        return s;
    }

    private DockPanel WithDropper()
    {
        var drop = StudioLook.Key(StudioLook.DropGlyph, Tr("캔버스에서 색 집기", "Pick a color from the canvas"), _ => DropWanted?.Invoke(), StudioField.Tall, tile: true);
        drop.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(drop, Dock.Right);
        var row = new DockPanel { Margin = new Thickness(0, 6, 0, 0) };
        row.Children.Add(drop);
        row.Children.Add(colour);
        return row;
    }

    /// A few soft colours to press.
    private UniformGrid PresetDots()
    {
        var presets = Presets;
        var row = new UniformGrid { Columns = presets.Length, Margin = new Thickness(0, 10, 0, 0) };
        foreach (var (hex, name) in presets)
        {
            var dot = new InvokeBorder(() =>
            {
                StudioLook.HandOver(Keyboard.FocusedElement as FrameworkElement);
                Apply(settings with { Background = hex });
            })
            {
                Tag = hex,
                ToolTip = name,
                IsOn = () => settings.Background == hex,
                Child = new ColourSwatch(hex, Dot, Dot, new CornerRadius(Dot / 2)),
                Background = Brushes.Transparent,
                HorizontalAlignment = HorizontalAlignment.Center,
                BorderThickness = new Thickness(Ring),
                Padding = new Thickness(Air),
                CornerRadius = new CornerRadius(Dot / 2 + Ring + Air),
            };
            dot.TakePointer();
            dot.TakeKeyboard();
            row.Children.Add(dot);
        }
        return row;
    }

    private static InvokeBorder Press(string label, FrameworkElement content, Action click)
    {
        var button = new InvokeBorder(() =>
        {
            StudioLook.HandOver(Keyboard.FocusedElement as FrameworkElement);
            click();
        })
        {
            Role = () => Radii.Row,
            Margin = new Thickness(-8, 0, -8, 0),
            Padding = new Thickness(8, 0, 8, 0),
            MinHeight = 36,
            Child = content,
        };
        System.Windows.Automation.AutomationProperties.SetName(button, label);
        button.TakePointer(plane: true);
        button.TakeKeyboard();
        return button;
    }

    /// A line of the column that does something, with no fill until the pointer is over it.
    private static SmoothBorder Quiet(char glyph, string label, Action click)
    {
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        var mark = Theme.Glyph(glyph, 12, Theme.P.TextDim);
        mark.Margin = new Thickness(0, 0, 9, 0);
        row.Children.Add(mark);
        row.Children.Add(Theme.Label(label, 13, Theme.P.TextDim, inBorder: true));
        return Press(label, row, click);
    }
}
