using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shapes;
using Bloom.Core;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// The places for a file from another window. They lie over the launcher only for the duration of the drag.
internal sealed class DropStrip : SmoothBorder
{
    private const int Most = 4;
    private const double Edge = 20, Gap = 8, Sign = 17, NameSize = 13, Seat = 32;
    private readonly TranslateTransform slide = new();
    private readonly MotionTrack move = new(), fade = new();

    public bool FoldersOnly { get; }

    public static string[] FilesIn(IReadOnlyList<string> paths) =>
        [.. paths.Where(p => !string.IsNullOrWhiteSpace(p) && !Directory.Exists(p))];

    public static bool Takes(LabKind kind, IReadOnlyList<string> files) =>
        Features.Shows(LabHomeBlocks.Key(kind)) && LabHomeBlocks.Takes(kind, files)
        && (kind != LabKind.TypeQa || files.Any(f => PictureFiles.IsPictureName(f) || TypeQaFonts.IsFontName(f)));

    /// The chat first (null), then the tools in the lab's order. A folder named like a picture is still a folder.
    internal static List<LabKind?> Fields(IReadOnlyList<string> paths)
    {
        var files = FilesIn(paths);
        if (files.Length == 0) return [];
        List<LabKind?> fields = [null];
        foreach (var kind in Enum.GetValues<LabKind>())
        {
            if (Takes(kind, files)) fields.Add(kind);
            if (fields.Count == Most) break;
        }
        return fields;
    }

    public DropStrip(IReadOnlyList<string> paths, Func<LabKind?, IReadOnlyList<string>, bool> take, int lit = -1)
    {
        Height = HomeCard.Least;
        Margin = new Thickness(Edge);
        VerticalAlignment = VerticalAlignment.Bottom;
        Padding = new Thickness(Gap);
        BorderThickness = new Thickness(1);
        CornerRadius = Radii.Card;
        RenderTransform = slide;
        MenuCard.Paint(this);
        LiftSoft(GlassLook.Window(Theme.P.Dark).Menu);

        var fields = Fields(paths);
        if (fields.Count == 0)
        {
            FoldersOnly = true;
            var note = Theme.T(Tr("폴더는 넣을 수 없습니다", "Folders cannot be added"), NameSize, Theme.P.Text);
            note.TextAlignment = TextAlignment.Center;
            Child = note;
            return;
        }
        var row = new Grid();
        for (int i = 0; i < fields.Count; i++)
        {
            if (i > 0) row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(Gap) });
            row.ColumnDefinitions.Add(new ColumnDefinition());
            var field = Field(fields[i], take, i == lit);
            Grid.SetColumn(field, row.ColumnDefinitions.Count - 1);
            row.Children.Add(field);
        }
        Child = row;
    }

    private static Grid Field(LabKind? kind, Func<LabKind?, IReadOnlyList<string>, bool> take, bool lit)
    {
        var field = new Grid { Background = Brushes.Transparent };
        var radius = Radii.Row;
        field.Children.Add(new Rectangle
        {
            Stroke = Theme.P.Track,
            StrokeDashArray = [4, 3],
            RadiusX = radius.TopLeft,
            RadiusY = radius.TopLeft,
            IsHitTestVisible = false,
        });
        var light = new SmoothBorder
        {
            CornerRadius = radius,
            Background = Theme.P.Selected,
            BorderBrush = Theme.P.Accent,
            BorderThickness = new Thickness(1),
            IsHitTestVisible = false,
            Opacity = lit ? 1 : 0,
        };
        field.Children.Add(light);
        var content = new StackPanel { VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
        var sign = Theme.Glyph(kind is { } k ? LabKindText.Glyph(k) : G.Chat, Sign, Theme.P.TileOff);
        var seat = new SmoothBorder
        {
            Width = Seat,
            Height = Seat,
            CornerRadius = Radii.Seat(Seat),
            Child = sign,
            HorizontalAlignment = HorizontalAlignment.Center,
            Margin = new Thickness(0, 0, 0, Gap / 2),
        };
        var name = Theme.T(kind is { } lab ? LabKindText.Name(lab) : Tr("AI에게 묻기", "Ask AI"), NameSize, Theme.P.Text);
        name.TextAlignment = TextAlignment.Center;
        content.Children.Add(seat);
        content.Children.Add(name);
        field.Children.Add(content);
        var track = new MotionTrack();
        Ink(lit);
        void Ink(bool on)
        {
            seat.Background = on ? Theme.P.Accent : Theme.P.Tile;
            sign.Foreground = on ? Theme.P.AccentInk : Theme.P.TileOff;
        }
        void Light(bool on)
        {
            if (on == lit) return;
            lit = on;
            Ink(on);
            double from = light.Opacity, to = on ? 1 : 0;
            track.Play(light, Motion.QuickMs, t => light.Opacity = from + (to - from) * Motion.Out(t), fade: true);
        }

        LabDrop.Wire(field, _ => true, files => take(kind, files), Light);
        // A failed hand-off must not be tried again as an attachment on the window.
        field.Drop += (_, e) =>
        {
            e.Effects = DragDropEffects.None;
            e.Handled = true;
        };
        return field;
    }

    public void Enter(Grid layout)
    {
        Grid.SetRowSpan(this, layout.RowDefinitions.Count);
        Panel.SetZIndex(this, 1);
        layout.Children.Add(this);
        move.MoveFrom(this, slide, new Vector(0, Motion.Step), Motion.Place);
        fade.Play(this, Motion.EnterMs, t => Opacity = Motion.Out(t), fade: true);
    }

    public void Leave(Grid layout)
    {
        IsHitTestVisible = false;
        move.Stop();
        double from = Opacity, y = slide.Y;
        if (Motion.Moves) move.Play(this, Motion.ExitMs, t => slide.Y = y + (Motion.Step - y) * t);
        fade.Play(this, Motion.ExitMs, t => Opacity = from * (1 - t), () => layout.Children.Remove(this), fade: true);
    }
}
