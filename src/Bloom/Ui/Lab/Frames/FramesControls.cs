using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Lab;

namespace Bloom.Ui;

/// The adjusting column of the frame result: the device list (a one-line dropdown when the column is short),
/// orientation (where the device turns), background, fit with its crop note, shadow and output size, and 복사 and
/// PNG 저장 under them. A change made here raises Changed with the
/// new settings; Show sets the controls from settings without raising anything.
internal sealed class FramesControls : Grid
{
    private const string Portrait = "portrait", Landscape = "landscape", Clear = "clear", Solid = "solid", Cover = "cover", Contain = "contain";
    private const string DefaultSolid = "#EEF1F6";
    private const double LabelWidth = 64;

    private readonly FramesDeviceList devices = new();
    private readonly Segmented orientation, background, fit, scale;
    private readonly FramesColourChip colour = new();
    private readonly Switch shadow = new(true);
    private readonly TextBlock cropNote = Theme.T("", 11.5, Theme.P.TextFaint, Theme.Regular, false);
    private readonly TextBlock pixels = Theme.T("", 11.5, Theme.P.TextFaint, Theme.Regular, false);
    private readonly FrameworkElement orientationRow, colourHolder;
    private readonly StackPanel list = new() { VerticalAlignment = VerticalAlignment.Top };
    private readonly StackPanel listBlock = new();
    private readonly Dropdown pick;
    private readonly FrameworkElement pickLine;
    private readonly ScrollViewer scroll;
    private double listHeight; // the device list's height when it last showed
    private FramesSettings settings = new();
    private string lastSolid = DefaultSolid;

    public FramesSettings Settings => settings;

    public event Action<FramesSettings>? Changed;

    public event Action? CopyClicked, SaveClicked;

    public FramesControls()
    {
        orientation = new Segmented([(Portrait, Tr("세로", "Portrait")), (Landscape, Tr("가로", "Landscape"))], Portrait);
        background = new Segmented([(Clear, Tr("투명", "Transparent")), (Solid, Tr("단색", "Solid"))], Clear);
        fit = new Segmented([(Cover, Tr("채우기", "Fill")), (Contain, Tr("전체", "Whole"))], Cover);
        scale = new Segmented([("1", "1x"), ("2", "2x"), ("3", "3x")], "2");

        RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

        var title = Theme.T(Tr("기기", "Device"), 12, Theme.P.TextFaint, Theme.Regular, false);
        title.Margin = new Thickness(2, 0, 0, 6);
        listBlock.Children.Add(title);
        listBlock.Children.Add(devices);
        list.Children.Add(listBlock);
        pick = new Dropdown(DeviceCatalog.All.Select(d => (d.Id, d.Label, (string?)null)).ToArray(), settings.Device);
        pickLine = Line(Tr("기기", "Device"), pick);
        pickLine.Visibility = Visibility.Collapsed;
        list.Children.Add(pickLine);
        list.Children.Add(Rule());

        orientationRow = Line(Tr("방향", "Orientation"), orientation);
        list.Children.Add(orientationRow);
        colour.Margin = new Thickness(0, 0, 8, 0);
        colourHolder = colour;
        list.Children.Add(Line(Tr("배경", "Background"), colour, background));
        list.Children.Add(Line(Tr("맞춤", "Fit"), fit));
        cropNote.TextWrapping = TextWrapping.Wrap;
        cropNote.Margin = new Thickness(LabelWidth, 0, 0, 6);
        cropNote.TextAlignment = TextAlignment.Right;
        list.Children.Add(cropNote);
        shadow.Cursor = Cursors.Hand;
        list.Children.Add(Line(Tr("그림자", "Shadow"), shadow));
        pixels.FontFamily = Theme.Mono;
        pixels.Margin = new Thickness(0, 0, 12, 0);
        list.Children.Add(Line(Tr("크기", "Size"), pixels, scale));

        scroll = new ScrollViewer
        {
            Content = list,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
            Focusable = false,
            Template = Launcher.ThinScroll(),
            Padding = new Thickness(0, 0, 8, 0),
        };
        Children.Add(scroll);

        var copy = ActionButton.Make(Tr("복사", "Copy"), ButtonTone.Plain, () => CopyClicked?.Invoke());
        copy.Margin = new Thickness(0);
        var save = ActionButton.Make(Tr("PNG 저장", "Save PNG"), ButtonTone.Accent, () => SaveClicked?.Invoke());
        var buttons = new Grid { Margin = new Thickness(0, 12, 0, 0) };
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        buttons.ColumnDefinitions.Add(new ColumnDefinition());
        SetColumn(save, 1);
        buttons.Children.Add(copy);
        buttons.Children.Add(save);
        SetRow(buttons, 1);
        Children.Add(buttons);

        devices.Picked += PickDevice;
        pick.Picked += PickDevice;
        scroll.SizeChanged += (_, _) => FitDevices();
        list.SizeChanged += (_, _) => FitDevices();
        orientation.Picked += v => Apply(settings with { Landscape = v == Landscape });
        background.Picked += v => Apply(settings with { Background = v == Solid ? lastSolid : FramesSettings.Transparent });
        colour.Picked += hex => Apply(settings with { Background = hex });
        fit.Picked += v => Apply(settings with { Fit = v == Contain ? FrameFitMode.Contain : FrameFitMode.Cover });
        scale.Picked += v => Apply(settings with { Scale = int.Parse(v, CultureInfo.InvariantCulture) });
        shadow.MouseLeftButtonUp += (_, e) =>
        {
            Apply(settings with { Shadow = !settings.Shadow });
            e.Handled = true;
        };
    }

    /// Sets every control from `s`, raising nothing.
    public void Show(FramesSettings s)
    {
        settings = s.Normalized();
        if (!settings.IsTransparent) lastSolid = settings.Background;
        devices.Pick(settings.Device);
        pick.Set(settings.Device);
        orientation.Set(settings.Turned ? Landscape : Portrait);
        orientationRow.Visibility = settings.Spec.CanRotate ? Visibility.Visible : Visibility.Collapsed;
        background.Set(settings.IsTransparent ? Clear : Solid);
        colourHolder.Visibility = settings.IsTransparent ? Visibility.Collapsed : Visibility.Visible;
        colour.Show(settings.IsTransparent ? lastSolid : settings.Background);
        fit.Set(settings.Fit == FrameFitMode.Contain ? Contain : Cover);
        shadow.On = settings.Shadow;
        scale.Set(settings.Scale.ToString(CultureInfo.InvariantCulture));
    }

    /// The note under 맞춤: how much of the picture the screen cuts off (nothing said when none is).
    public void ShowCrop(double cropped)
    {
        int percent = (int)Math.Round(cropped * 100);
        cropNote.Text = settings.Fit == FrameFitMode.Cover && percent > 0 ? Tr($"그림의 {percent}%가 잘립니다", $"{percent}% of the picture is cropped") : "";
        cropNote.Visibility = cropNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    /// The output size as text, beside 크기.
    public void ShowPixels(string text) => pixels.Text = text;

    private void PickDevice(string id) => Apply(settings with { Device = id, Landscape = settings.Landscape && (DeviceCatalog.Find(id)?.CanRotate ?? false) });

    /// The device list shows while the column holds it with every other control; on a short window (1280×720) the
    /// device is picked from a one-line dropdown instead, so the options under it stay in view without scrolling.
    private void FitDevices()
    {
        bool listed = listBlock.Visibility == Visibility.Visible;
        if (listed && listBlock.ActualHeight > 0) listHeight = listBlock.ActualHeight;
        if (listHeight <= 0 || scroll.ActualHeight <= 0) return;
        double shown = listed ? listBlock.ActualHeight : pickLine.ActualHeight + pickLine.Margin.Top + pickLine.Margin.Bottom;
        bool fits = list.ActualHeight - shown + listHeight <= scroll.ActualHeight;
        listBlock.Visibility = fits ? Visibility.Visible : Visibility.Collapsed;
        pickLine.Visibility = fits ? Visibility.Collapsed : Visibility.Visible;
    }

    private void Apply(FramesSettings next)
    {
        Show(next);
        Changed?.Invoke(settings);
    }

    private static FrameworkElement Line(string label, params FrameworkElement[] controls)
    {
        var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), MinHeight = 32 };
        var name = Theme.T(label, 12.5, Theme.P.Text, Theme.Regular, false);
        name.Width = LabelWidth;
        name.Margin = new Thickness(2, 0, 0, 0);
        DockPanel.SetDock(name, Dock.Left);
        row.Children.Add(name);
        var right = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in controls) right.Children.Add(c);
        row.Children.Add(right);
        return row;
    }

    private static FrameworkElement Rule() => new SmoothBorder { Height = 1, Background = Theme.P.Line, Margin = new Thickness(0, 10, 0, 6) };
}
