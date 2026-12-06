using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Lab;

namespace Bloom.Ui;

/// Before the experiment starts: a place to drop, paste or pick the picture (a capture, or a file), the AI's model chips
/// and 시작. The Lens sends a capture in through SetPicture.
internal sealed class FramesStartPanel : Grid
{
    private const double ContentMaxWidth = 1240, SideWidth = 380, Gap = 28, ZoneMinHeight = 440, ZoneFloor = 260, ZoneRadius = 12, ThumbMargin = 20, ThumbMaxHeight = 600;
    private const double DashLength = 5, DashGap = 4, ZoneLine = 1.5;
    private const char PictureGlyph = '';
    private const double StartDimmed = 0.45;

    /// The page margins around the panel.
    public static readonly Thickness PageMargin = new(24);

    /// The thumbnail is decoded no wider than this (it is drawn at most ThumbMaxHeight high).
    private const int ThumbDecodeWidth = 1600;

    private readonly ILabHost host;
    private readonly SmoothBorder zone = new();
    private readonly Rectangle dashes = new();
    private readonly StackPanel empty = new() { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
    private readonly Grid filled = new() { Visibility = Visibility.Collapsed };
    private readonly Image thumb = new() { Stretch = Stretch.Uniform, MaxHeight = ThumbMaxHeight };
    private readonly TextBlock name = Theme.T("", 12.5, Theme.P.Text, Theme.Medium, true);
    private readonly TextBlock hint = Theme.T("", 12, Theme.P.TextFaint, Theme.Regular, false);
    private readonly SmoothBorder startKey;
    private readonly Grid side = new();

    /// The file picker's title for the picture to frame.
    public static string PickTitle => Tr("틀에 넣을 이미지", "Picture to frame");

    /// The picture waiting, or null.
    public string? Picture { get; private set; }

    /// 시작 was pressed with a picture in.
    public event Action? Started;

    public FramesStartPanel(LabSession session, ILabHost host)
    {
        this.host = host;
        MaxWidth = ContentMaxWidth;
        Margin = PageMargin;
        VerticalAlignment = VerticalAlignment.Top;
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
        ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(SideWidth) });

        BuildZone();
        Children.Add(zone);

        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        side.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        side.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        var top = new StackPanel();
        var label = Theme.T("AI", 12, Theme.P.TextDim, Theme.Regular, false);
        label.Margin = new Thickness(0, 4, 0, 8);
        top.Children.Add(label);
        top.Children.Add(new LabAiChips(session) { HorizontalAlignment = HorizontalAlignment.Left });
        side.Children.Add(top);
        startKey = ActionButton.Make(Tr("시작", "Start"), ButtonTone.Accent, Start);
        startKey.Opacity = StartDimmed;
        var foot = new DockPanel { VerticalAlignment = VerticalAlignment.Bottom };
        DockPanel.SetDock(startKey, Dock.Right);
        foot.Children.Add(startKey);
        hint.VerticalAlignment = VerticalAlignment.Center;
        foot.Children.Add(hint);
        SetRow(foot, 2);
        side.Children.Add(foot);
        SetColumn(side, 2);
        Children.Add(side);

        Show(null);
    }

    /// The zone and the side column are ZoneMinHeight tall where the page has room; on a short window (1280×720 under
    /// 새 실험's cards) they take the height there is, down to ZoneFloor, so 시작 at the side column's foot stays in view.
    protected override Size MeasureOverride(Size constraint)
    {
        double tall = double.IsInfinity(constraint.Height) ? ZoneMinHeight : Math.Clamp(constraint.Height, ZoneFloor, ZoneMinHeight);
        zone.MinHeight = tall;
        side.MinHeight = tall;
        return base.MeasureOverride(constraint);
    }

    /// Takes the picture (the first of `files` that is one); false when none is.
    public bool Take(IReadOnlyList<string> files)
    {
        if (PictureFiles.Only(files).FirstOrDefault() is not { } path) return false;
        Show(path);
        return true;
    }

    private void Show(string? path)
    {
        Picture = path;
        bool has = path is not null;
        empty.Visibility = has ? Visibility.Collapsed : Visibility.Visible;
        filled.Visibility = has ? Visibility.Visible : Visibility.Collapsed;
        thumb.Source = has ? PictureFiles.Load(path!, ThumbDecodeWidth) : null;
        name.Text = has ? System.IO.Path.GetFileName(path!) : "";
        hint.Text = has ? "" : Tr("시작하려면 이미지를 넣으세요", "Add a picture to start");
        startKey.Opacity = has ? 1 : StartDimmed;
        startKey.Cursor = has ? Cursors.Hand : Cursors.Arrow;
    }

    private void Start()
    {
        if (Picture is not null) Started?.Invoke();
    }

    private void BuildZone()
    {
        zone.Role = () => Radii.Card(ZoneRadius);
        zone.Look = c => c.Background = Theme.P.Card;
        dashes.RadiusX = dashes.RadiusY = ZoneRadius;
        dashes.StrokeThickness = ZoneLine;
        dashes.StrokeDashArray = [DashLength, DashGap];
        dashes.Stroke = Theme.P.EdgeStrong;
        dashes.Margin = new Thickness(ZoneLine / 2);
        dashes.IsHitTestVisible = false;

        var icon = Theme.Glyph(PictureGlyph, 28, Theme.P.TextDim);
        icon.Margin = new Thickness(0, 0, 0, 12);
        empty.Children.Add(icon);
        var title = Theme.T(Tr("이미지를 끌어다 놓으세요", "Drop a picture here"), 14, Theme.P.Text, Theme.Semi, false);
        title.HorizontalAlignment = HorizontalAlignment.Center;
        empty.Children.Add(title);
        var how = Theme.T(Tr("Ctrl+V로 붙여넣거나 PNG, JPG, WebP 파일을 놓으세요", "Paste with Ctrl+V or drop a PNG, JPG or WebP file"), 12, Theme.P.TextFaint, Theme.Regular, false);
        how.Margin = new Thickness(0, 6, 0, 14);
        how.HorizontalAlignment = HorizontalAlignment.Center;
        empty.Children.Add(how);
        var pick = ActionButton.Make(Tr("파일 고르기", "Choose a file"), ButtonTone.Plain, PickFile);
        pick.Margin = new Thickness(0);
        pick.HorizontalAlignment = HorizontalAlignment.Center;
        empty.Children.Add(pick);

        filled.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
        filled.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        thumb.Margin = new Thickness(ThumbMargin, ThumbMargin, ThumbMargin, 8);
        filled.Children.Add(thumb);
        var caption = new DockPanel { Margin = new Thickness(ThumbMargin, 0, ThumbMargin, 14) };
        var change = ActionButton.Make(Tr("이미지 바꾸기", "Change picture"), ButtonTone.Plain, PickFile);
        change.Margin = new Thickness(12, 0, 0, 0);
        DockPanel.SetDock(change, Dock.Right);
        caption.Children.Add(change);
        name.VerticalAlignment = VerticalAlignment.Center;
        caption.Children.Add(name);
        SetRow(caption, 1);
        filled.Children.Add(caption);

        var inner = new Grid();
        inner.Children.Add(dashes);
        inner.Children.Add(empty);
        inner.Children.Add(filled);
        zone.Child = inner;

        LabDrop.Wire(zone, files => files.Any(PictureFiles.IsPicture), Take, on => dashes.Stroke = on ? Theme.P.Accent : Theme.P.EdgeStrong);
    }

    private void PickFile()
    {
        if (LabFileDialog.Open(host.Owner, PickTitle, PictureFiles.Filter) is { } path) Take([path]);
    }
}
