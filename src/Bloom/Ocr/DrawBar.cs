using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Bloom.Search;
using Bloom.Ui;

namespace Bloom.Ocr;

/// The bar beside a picked area: what can be done with it, each with its name, and 복사. 그리기 opens a second, smaller
/// plane with the drawing tools (DrawTools), made only when it is first opened.
internal sealed class DrawBar
{
    private const double Inset = 5, Icon = 17;

    private readonly Canvas canvas;
    private readonly DrawLayer layer;
    private readonly DrawTheme theme;
    private readonly SmoothBorder main;
    private readonly BarButton draw, record;
    private DrawTools? tools;
    private BarPlace place;
    private bool shown = true;

    /// The drawing tools show.
    public bool Open { get; private set; }

    public DrawBar(Canvas canvas, DrawLayer layer, DrawTheme theme, bool quickSave)
    {
        (this.canvas, this.layer, this.theme) = (canvas, layer, theme);
        var row = new StackPanel { Orientation = Orientation.Horizontal };
        BarButton Add(FrameworkElement icon, string name, string tip, Action click)
        {
            var b = BarButton.Named(icon, name, tip, click);
            b.Margin = new Thickness(0.5, 0, 0.5, 0);
            row.Children.Add(b);
            return b;
        }
        BarButton Go(char glyph, string name, string tip, string then) => Add(Theme.Glyph(glyph, Icon, DrawTheme.Named), name, tip, () => layer.Finish(then));

        draw = Add(Theme.Glyph(G.Pen, Icon, DrawTheme.Named), Tr("그리기", "Draw"), Tr("펜, 색, 굵기를 펼치거나 접습니다", "Show or hide pens, colors, and sizes"), layer.TurnTools);
        row.Children.Add(BarButton.Rule(34));
        Go(G.Letters, Tr("글자 복사", "Copy text"), Tr("글자를 복사합니다. 이 PC에서 인식하며 AI 사용량은 없습니다.", "Copy recognized text locally. No AI usage"), "text");
        Go(G.Globe, Tr("번역", "Translate"), Tr("글자를 읽어 번역합니다 (사용량 1회)", "Read and translate text (1 credit)"), "translate");
        Add(Theme.Sparkle(Icon, DrawTheme.Named), Tr("묻기", "Ask"), Tr("AI에게 묻기", "Ask AI"), () => layer.Finish("ask")); // Bloom Lens' own words
        Go(G.Pin, Tr("고정", "Pin"), Tr("화면에 고정", "Pin to Screen"), "pin");
        row.Children.Add(BarButton.Rule(34));
        if (quickSave)
        {
            Go(G.Save, Tr("저장", "Save"), Tr("바로 저장", "Save Now") + " (Ctrl+S)", "save");
            Go(G.SaveAs, Tr("다른 이름", "Save As"), Tr("다른 이름으로 저장…", "Save As…") + " (Ctrl+Shift+S)", "saveas");
        }
        else Go(G.Save, Tr("저장", "Save"), Tr("그림 저장…", "Save Image…") + " (Ctrl+S)", "save");
        Go(G.Palette, Tr("팔레트", "Palette"), Tr("컬러 팔레트 만들기 (그린 내용 포함)", "Create color palette (including drawings)"), "palette");
        record = Go(G.Video, Tr("녹화", "Record"), Tr("화면 녹화, 이 영역을 영상으로 녹화합니다", "Record screen, record this area as a video"), "record");
        row.Children.Add(Copy());
        var close = BarButton.Plain(Theme.Glyph(G.Close, 13, DrawTheme.Tool), Tr("취소 (Esc)", "Cancel (Esc)"), () => layer.Finish(""));
        close.Margin = new Thickness(2, 0, 0, 0);
        row.Children.Add(close);

        main = Put(BarButton.Plane(row, Inset));
        main.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
    }

    /// 복사, with its key under it, on the accent's plane.
    private SmoothBorder Copy()
    {
        var ink = DrawTheme.Brush(theme.AccentInk);
        var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        var copy = Theme.T(Tr("복사", "Copy"), 14, ink, Theme.Semi, false);
        var key = Theme.T("Enter", 11.5, ink, null, false);
        key.Opacity = 0.7;
        key.Margin = new Thickness(0, 1, 0, 0);
        foreach (var word in new[] { copy, key })
        {
            word.HorizontalAlignment = HorizontalAlignment.Center;
            words.Children.Add(word);
        }
        var plane = new SmoothBorder
        {
            Background = DrawTheme.Brush(theme.Accent),
            Role = () => Radii.Control(BarButton.Tall),
            MinWidth = 72,
            Height = BarButton.Tall,
            Padding = new Thickness(10, 0, 10, 1),
            Margin = new Thickness(4, 0, 2, 0),
            Cursor = Cursors.Hand,
            Child = words,
        };
        plane.MouseLeftButtonUp += (_, e) =>
        {
            layer.Finish("capture");
            e.Handled = true;
        };
        return plane;
    }

    /// Over the ink and the area's handles.
    private const int Above = 2;

    private SmoothBorder Put(SmoothBorder plane)
    {
        plane.PreviewMouseLeftButtonDown += (_, _) => layer.Know();
        Panel.SetZIndex(plane, Above);
        canvas.Children.Add(plane);
        return plane;
    }

    /// The drawing tools shown or folded.
    public void Turn(bool open)
    {
        Open = open;
        if (open && tools is null)
        {
            tools = new DrawTools(layer);
            Put(tools.Plane);
            layer.Tell(tools);
            Lay();
        }
        draw.Choose(open, DrawTheme.Chosen, DrawTheme.Bright);
        See();
    }

    /// Away while the area is dragged, back when it is let go.
    public void Show(bool on)
    {
        shown = on;
        See();
    }

    private void See()
    {
        main.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
        if (tools is not null) tools.Plane.Visibility = shown && Open ? Visibility.Visible : Visibility.Collapsed;
    }

    /// What is in hand changed: shown on the tools, once there are any.
    public void Tell()
    {
        record.Can(!layer.Covered); // recording takes the live screen, not the covered picture
        if (tools is not null) layer.Tell(tools);
    }

    /// Beside the area `sel` in the `room` overlay (DIPs), off `keepOff`.
    public void Place(Rect sel, Size room, IReadOnlyList<Rect> keepOff)
    {
        place = BarPlace.At(sel, room, main.DesiredSize, DrawTools.Tall, keepOff);
        Lay();
    }

    private void Lay()
    {
        Canvas.SetLeft(main, place.X);
        Canvas.SetTop(main, place.Main);
        if (tools is null) return;
        Canvas.SetLeft(tools.Plane, place.X);
        Canvas.SetTop(tools.Plane, place.Tools);
    }

    /// Where the bar is, with room for its tools (DIPs): what the hint keeps off.
    public Rect Box => new(place.X, Math.Min(place.Main, place.Tools), main.DesiredSize.Width, main.DesiredSize.Height + BarPlace.Between + DrawTools.Tall);

    public void Remove()
    {
        canvas.Children.Remove(main);
        if (tools is not null) canvas.Children.Remove(tools.Plane);
    }
}
