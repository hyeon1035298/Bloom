using System;
using System.Windows;
using System.Windows.Media;
using Bloom.Search;
using static Bloom.Ui.ArtKit;

namespace Bloom.Ui;

/// 디자인 실험실's pictures: one per experiment (what goes in and what comes out, drawn small), and one per place it
/// opens from (the AI chat window's tab, the launcher's search, Bloom Lens' button).
internal sealed partial class TutorialArt
{
    /// The experiments' pictures and the places' pictures, each laid out for one size (Fixed).
    public const double LabKindWidth = 112, LabKindHeight = 64, LabWhereWidth = 156, LabWhereHeight = 58;

    /// A reference picture (a hill under the sun), an arrow, and the prompt it becomes: its first line in the accent.
    private void LabImagePrompt()
    {
        var picture = new Rect(4, 12, 42, 40);
        Box(picture, 6, tone.Deep, tone.Line);
        dc.PushClip(Shape(picture, 6));
        dc.DrawEllipse(B(Fade(tone.Accent, .9)), null, new Point(picture.X + 30, picture.Y + 12), 5, 5);
        var hill = new StreamGeometry();
        using (var g = hill.Open())
        {
            g.BeginFigure(new Point(picture.X, picture.Bottom), true, true);
            g.LineTo(new Point(picture.X + 14, picture.Y + 20), true, false);
            g.LineTo(new Point(picture.X + 24, picture.Y + 29), true, false);
            g.LineTo(new Point(picture.X + 32, picture.Y + 22), true, false);
            g.LineTo(new Point(picture.Right, picture.Y + 31), true, false);
            g.LineTo(new Point(picture.Right, picture.Bottom), true, false);
        }
        hill.Freeze();
        dc.DrawGeometry(B(Fade(tone.Blue, .75)), null, hill);
        dc.Pop();
        Arrow(52, picture.Y + picture.Height / 2, 10);
        var prompt = new Rect(68, 8, 42, 48);
        Raised(prompt, 6);
        Bar(prompt.X + 7, prompt.Y + 9, 24, 4, tone.Accent);
        double[] lines = [28, 22, 26, 18];
        for (int i = 0; i < lines.Length; i++) Bar(prompt.X + 7, prompt.Y + 19 + i * 7, lines[i], 3, tone.Stroke);
    }

    /// Letters on their guides (the baseline and the x-height), measured by a bracket in the accent.
    private void LabTypeQa()
    {
        var t = words.Of("Aa", 34, FontWeights.SemiBold, tone.Text, Theme.Sans);
        double x = Math.Round((w - t.Width) / 2) - 6, top = Math.Round((h - t.Height) / 2);
        double baseline = top + t.Baseline, xHeight = baseline - 34 * .52, capHeight = baseline - 34 * .7;
        var guide = new Pen(B(Fade(tone.Faint, .7)), 1) { DashStyle = new DashStyle([3, 2.0], 0) };
        guide.Freeze();
        foreach (double y in new[] { baseline, xHeight })
            dc.DrawLine(guide, new Point(6, Snap(y) + .5), new Point(w - 6, Snap(y) + .5));
        dc.DrawText(t, new Point(Snap(x), Snap(top)));
        var pen = Round(tone.Accent, 1.5);
        double bracket = x + t.Width + 9;
        dc.DrawLine(pen, new Point(bracket, capHeight), new Point(bracket, baseline));
        dc.DrawLine(pen, new Point(bracket - 3, capHeight), new Point(bracket + 3, capHeight));
        dc.DrawLine(pen, new Point(bracket - 3, baseline), new Point(bracket + 3, baseline));
    }

    /// A canvas of what was taken: four colours, a type sample and the rules as lines.
    private void LabTaste()
    {
        var canvas = new Rect(6, 6, 100, 52);
        Raised(canvas, 7);
        uint[] colours = [tone.Accent, tone.Blue, tone.Parts[1], tone.Warn];
        for (int i = 0; i < colours.Length; i++)
            dc.DrawEllipse(B(colours[i]), null, new Point(canvas.X + 15 + i * 17, canvas.Y + 16), 6.5, 6.5);
        Put(words.Of("Aa", 15, FontWeights.SemiBold, tone.Text, Theme.Sans), canvas.X + 9, canvas.Y + 38);
        Bar(canvas.X + 38, canvas.Y + 33, 50, 3.5, tone.Stroke);
        Bar(canvas.X + 38, canvas.Y + 41, 36, 3.5, tone.Stroke);
    }

    /// A screenshot inside a phone's frame, over two soft colours as a mock-up shows it.
    private void LabFrames()
    {
        Blob(new Point(w / 2 - 22, h / 2 + 2), 26, Fade(tone.Accent, .4));
        Blob(new Point(w / 2 + 22, h / 2 + 6), 26, Fade(tone.Blue, .34));
        var phone = new Rect(Math.Round(w / 2 - 16), 2, 32, 60);
        Lift(phone, 8, tone.Shade);
        Box(phone, 8, tone.Dark ? 0xFF4A4A52u : 0xFF3F3F46u);
        var screen = phone;
        screen.Inflate(-2.5, -2.5);
        Box(screen, 6, tone.Deep);
        Bar(screen.X + screen.Width / 2 - 5, screen.Y + 3, 10, 3, tone.Dark ? 0xFF4A4A52u : 0xFF3F3F46u);
        Tile(new Rect(screen.X + 4, screen.Y + 11, screen.Width - 8, 15), 3, Fade(tone.Accent, .85));
        Bar(screen.X + 4, screen.Y + 31, 18, 3, tone.Stroke);
        Bar(screen.X + 4, screen.Y + 38, 14, 3, tone.Stroke);
        Bar(screen.X + 4, screen.Y + 45, 16, 3, tone.Stroke);
    }

    /// The AI chat window: 실험실 chosen in the list at its left, and the experiments' cards beside it.
    private void LabChat()
    {
        const double side = 58, line = 16;
        var r = new Rect(6, 3, w - 12, h - 6);
        Inside(r, 8, () =>
        {
            dc.DrawRectangle(B(tone.Line), null, new Rect(r.X + side, r.Y, 1, r.Height));
            for (int i = 0; i < 3; i++)
            {
                var row = new Rect(r.X, r.Y + 2 + i * line, side, line);
                bool lab = i == 2;
                Row(row, lab);
                double cy = row.Y + line / 2;
                Icon(i switch { 0 => G.Pen, 1 => G.Search, _ => G.Palette }, 8.5, lab ? tone.Text : tone.Faint, row.X + 12, cy);
                if (lab) Put(Say(Tr("실험실", "Lab"), 9.5, FontWeights.Normal, tone.Text, side - 20 - 6), row.X + 20, cy);
                else Bar(row.X + 20, cy - 1.5, i == 0 ? 20 : 26, 3, tone.Stroke);
            }
            for (int i = 0; i < 4; i++)
            {
                var card = new Rect(r.X + side + 7 + i % 2 * 40, r.Y + 7 + i / 2 * 21, 36, 17);
                Tile(card, 4, tone.Wash);
                Bar(card.X + 6, card.Y + 7, i % 3 == 0 ? 20 : 15, 3, tone.Stroke);
            }
        });
    }

    /// The launcher with 디자인 실험실 typed and found.
    private void LabLauncher()
    {
        var r = new Rect(10, 4, w - 20, 50);
        string name = Tr("디자인 실험실", "Design Lab");
        Inside(r, 9, () =>
        {
            Query(new Rect(r.X, r.Y, r.Width, 24), name, caret: true);
            var row = new Rect(r.X, r.Y + 24, r.Width, 26);
            Row(row, true);
            IconTile(row.X + 11, row.Y + 13, G.Palette, tone.Accent, chosen: true);
            Put(Say(name, 10, FontWeights.Normal, tone.Text, row.Right - 10 - (row.X + 32)), row.X + 32, row.Y + 13);
        });
    }

    /// Lines of a page, a part of them picked, and the line of Lens' list that sends it to the lab, chosen.
    private void LabLens()
    {
        double[] text = [64, 96, 82, 58];
        for (int i = 0; i < text.Length; i++) Bar(14, 8 + i * 11, text[i], 4, tone.Stroke);
        Picked(new Rect(8, 13, 92, 24));
        var t = Say(Tr("실험실로 보내기", "Send to Design Lab"), 9.5, FontWeights.SemiBold, tone.Text, w - 60);
        double wide = Math.Ceiling(t.Width) + 24;
        var list = new Rect(w - 14 - wide, 29, wide, 24);
        Inside(list, 7, () => Row(Rect.Inflate(list, 0, -1), true));
        PutMid(t, list.X + list.Width / 2, list.Y + list.Height / 2);
    }
}
