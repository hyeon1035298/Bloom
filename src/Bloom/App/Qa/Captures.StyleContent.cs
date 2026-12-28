using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.App;

/// `--qa-set styles`, what sits inside the windows: a menu (PopupMenu's own card, a row chosen) beside the controls
/// (switches off and on, a segmented choice, a slider, a button, key caps, a dropdown) on the window's ground, in the
/// style and theme shown. Nothing here opens on a screen.
internal static partial class Captures
{
    private static void ContentSheet(string file)
    {
        var menu = new PopupMenu().Sample(new List<ActionItem>
        {
            new() { Title = Tr("열기", "Open"), Glyph = G.App },
            new() { Title = Tr("파일 위치 열기", "Open file location"), Glyph = G.Folder },
            new() { Title = "" },
            new() { Title = Tr("즐겨찾기에 추가", "Add to Favorites"), Glyph = G.Star },
            new() { Title = Tr("이름 바꾸기", "Rename"), Glyph = G.Pen },
            new() { Title = Tr("검색에서 숨기기", "Hide from search"), Glyph = G.Hide, Danger = true },
        }, select: 2);
        menu.VerticalAlignment = VerticalAlignment.Top;

        var controls = new StackPanel { Margin = new Thickness(24, 20, 24, 20), Width = 320 };
        void Line(string title, FrameworkElement control)
        {
            var g = new Grid { Margin = new Thickness(0, 0, 0, 14) };
            g.Children.Add(Theme.T(title, 13, Theme.P.Text, Theme.Medium));
            control.HorizontalAlignment = HorizontalAlignment.Right;
            g.Children.Add(control);
            controls.Children.Add(g);
        }
        Line(Tr("꺼짐", "Off"), new Switch(false));
        Line(Tr("켜짐", "On"), new Switch(true));
        Line(Tr("스타일", "Style"), new Segmented(new[] { (UiStyle.DefaultKey, Tr("기본", "Default")), (UiStyle.GlassKey, Tr("글래스", "Glass")) }, UiStyle.GlassKey));
        Line(Tr("크기", "Size"), new LevelSlider(40, 0, 100, v => v + "%"));
        Line(Tr("실행", "Run"), ButtonLook.Apply(new SmoothBorder
        {
            Role = () => Radii.Control(28),
            Height = 28,
            Padding = new Thickness(12, 0, 12, 0),
            Child = Theme.Label(Tr("복사", "Copy"), 12, Theme.P.Text, Theme.Medium, inBorder: true),
        }));
        Line(Tr("단축키", "Shortcuts"), Keys.Caps("Ctrl+Shift+Enter"));
        Line(Tr("테마", "Theme"), new Dropdown(new (string, string, string?)[] { ("a", Tr("오른쪽 아래", "Bottom right"), null) }, "a"));

        var sheet = new Grid { Background = Theme.P.Solid };
        sheet.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sheet.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        sheet.Children.Add(controls);
        Grid.SetColumn(menu, 1);
        menu.Margin = new Thickness(0, 16, 24, 24);
        sheet.Children.Add(menu);
        sheet.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        sheet.Arrange(new Rect(sheet.DesiredSize));
        Shots.Save(sheet, file);
    }
}
