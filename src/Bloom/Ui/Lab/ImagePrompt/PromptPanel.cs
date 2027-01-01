using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using Bloom.App;
using Bloom.Lab;
using Bloom.Search;

namespace Bloom.Ui;

/// Image to Prompt's right column over its prompts: the chosen layer's place, colour and words, each typed into; or a
/// drawn picture's size and what is done with it; or, with nothing chosen, the one line. 전체 복사 at the foot has the
/// layers' prompts.
internal sealed class PromptPanel(StudioProps page, ILabHost host)
{
    private const double PromptLeast = 100, PromptMost = 260, LineMost = 120, LineMostAlone = 400;

    private static readonly string[] Sides = ["X", "Y", "W", "H"];

    private readonly StudioField?[] place = new StudioField?[Sides.Length];
    private TextBlock? share;
    private StudioField? colour;
    private StudioText? prompt;

    /// The layer with this id is changed by hand: what it becomes is worked out from the layer as it is then; null when
    /// what was typed is no value for it. A field hands its value over when it is left, which may be after another layer
    /// was chosen: it always names its own.
    public Func<string, Func<PromptLayer, PromptLayer?>, bool>? Edit { get; init; }

    /// The eyedropper is asked for.
    public Action? DropWanted { get; init; }

    private bool Copy(string text) => LabClipboard.Text(host, text);

    public void ShowLayer(ImagePromptDoc doc, PromptLayer layer)
    {
        bool named = layer.Name.Length > 0, filled = layer.Prompt.Length > 0;
        page.Clear().Title(named ? layer.Name : layer.Id, named ? layer.Id : null,
            filled ? StudioLook.CopyKey(Tr("이 레이어 프롬프트 복사", "Copy this layer's prompt"), () => Copy(prompt!.Text)) : null);
        if (layer.Box is not null)
        {
            for (int i = 0; i < Sides.Length; i++)
            {
                int side = i;
                place[i] = new StudioField(Sides[i], "", text => Percent(text) is { } v && Edit!(layer.Id, l => Moved(l, side, v)));
            }
            page.Section(Tr("위치", "Place"), null, StudioProps.Pairs([.. place.OfType<UIElement>()]));
        }
        else
        {
            Array.Clear(place);
            if (filled) page.Section(Tr("위치", "Place"), null, StudioProps.Words(Tr("AI가 이 레이어의 위치를 알려 주지 않았습니다.", "The AI did not say where this layer lies."), faint: true));
        }
        if (filled)
        {
            colour = StudioColour.Field("", hex => Edit!(layer.Id, l => l.WithHex(hex)), share = StudioRow.Meta(""));
            page.Section(Tr("색", "Color"), null, WithDropper(colour));
        }
        else colour = null;
        string title = Tr("프롬프트", "Prompt");
        prompt = new StudioText(layer.Prompt, filled ? "" : Tr("이 레이어는 비어 있습니다", "This layer is empty"), PromptLeast, PromptMost, text => Edit!(layer.Id, l => l with { Prompt = text }), name: title);
        page.Section(title, null, prompt);
        OneLine(doc, LineMost);
        Refresh(doc, layer);
    }

    /// The layer's values as they are now, in the fields that are not being typed in.
    public void Refresh(ImagePromptDoc doc, PromptLayer layer)
    {
        if (layer.Box is { } box) Moving(box);
        prompt?.Show(layer.Prompt);
        if (colour is null || share is null) return;
        string hex = layer.Hex() ?? "";
        colour.Value = hex;
        share.Text = StudioColour.ShareOf(hex, doc.Palette.Select(c => (c.Hex, c.Share))) is { } s ? StudioColour.Percent(s) : "";
    }

    /// The layer's frame is being moved by hand: its numbers follow.
    public void Moving(LayerBox box)
    {
        double[] now = [box.X, box.Y, box.W, box.H];
        for (int i = 0; i < now.Length; i++)
            if (place[i] is { } f) f.Value = Math.Round(now[i] * LayerBox.Full).ToString(CultureInfo.InvariantCulture) + "%";
    }

    /// Nothing is chosen: the one line and what to copy.
    public void ShowAll(ImagePromptDoc doc)
    {
        page.Clear().Title(Tr("프롬프트", "Prompt"));
        OneLine(doc, LineMostAlone);
    }

    private static double? Percent(string text) =>
        double.TryParse(text.TrimEnd('%', ' '), NumberStyles.Float, CultureInfo.InvariantCulture, out double v) ? v : null;

    /// The layer with one side of its place at `percent` of the picture.
    private static PromptLayer? Moved(PromptLayer layer, int side, double percent)
    {
        if (layer.Box is not { } b) return null;
        double[] now = [b.X, b.Y, b.W, b.H];
        now[side] = percent / LayerBox.Full;
        return LayerBox.On(now[0], now[1], now[2], now[3]) is { } moved ? layer with { Box = moved } : null;
    }

    private DockPanel WithDropper(StudioField field)
    {
        var drop = StudioLook.Key(StudioLook.DropGlyph, Tr("캔버스에서 색 집기", "Pick a color from the canvas"), _ => DropWanted?.Invoke(), StudioField.Tall, tile: true);
        drop.Margin = new Thickness(8, 0, 0, 0);
        DockPanel.SetDock(drop, Dock.Right);
        var row = new DockPanel();
        row.Children.Add(drop);
        row.Children.Add(field);
        return row;
    }

    private void OneLine(ImagePromptDoc doc, double most)
    {
        if (doc.OneLine.Length > 0)
        {
            var words = StudioProps.Words(doc.OneLine);
            words.MaxHeight = most;
            words.TextTrimming = TextTrimming.CharacterEllipsis;
            words.ToolTip = doc.OneLine;
            page.Section(Tr("한 줄 프롬프트", "One-line prompt"), StudioLook.CopyKey(Tr("한 줄 프롬프트 복사", "Copy the one-line prompt"), () => Copy(doc.OneLine)), words);
        }
        if (doc.Layers.Count == 0) return;
        page.Foot(StudioLook.Big(G.Copy, Tr("전체 복사", "Copy all"), () =>
        {
            if (Copy(doc.LayersText())) host.Toast(LabClipboard.Done);
        }));
    }

    /// "이미지 1".
    public static string NameOf(LabResult picture) => Tr($"이미지 {picture.Round}", $"Picture {picture.Round}");

    /// A drawn picture: who drew it and when, 크게 보기, 복사, PNG 저장.
    public void ShowPicture(LabResult picture, string file, string size)
    {
        page.Clear().Title(NameOf(picture), picture.Note, StudioLook.Key(G.NewWindow, Tr("크게 보기", "Open"), _ => host.Open(file)));
        page.Section(null, null,
            StudioProps.Line(Tr("크기", "Size"), StudioRow.Meta(size)),
            StudioProps.Line(Tr("만든 시간", "Made"), StudioRow.Meta(File.Exists(file) ? Engine.Ago(File.GetLastWriteTime(file)) : "")));
        page.Foot(StudioProps.Two(
            StudioLook.Big(G.Copy, Tr("복사", "Copy"), () =>
            {
                if (LabClipboard.Picture(host, file)) host.Toast(LabClipboard.Done);
            }, main: false),
            StudioLook.Big(G.Save, Tr("PNG 저장", "Save PNG"), () => LabSave.Png(host, file, picture.Name + ".png"))));
    }
}
