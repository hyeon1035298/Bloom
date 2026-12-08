using System.Collections.Generic;
using System.Text;

namespace Bloom.Ocr.GoogleLens;

/// Reads Lens's answer (LensOverlayServerResponse) into a LensReading. The text's paragraphs and the translations
/// (deep_gleams) come as two lists in one order: the n-th translation is the n-th paragraph's, and its lines lie where
/// the paragraph's lines are (the answer gives no places for the translation itself), as chrome-lens-py and Chrome's own
/// overlay read it. Field numbers from Chromium's third_party/lens_server_proto.
internal static class LensResponse
{
    private const int Success = 1, Normalized = 1;

    /// `width` × `height`: the size of the picture sent, for boxes Lens gives in its pixels rather than in shares.
    public static LensReading Parse(byte[] body, int width, int height)
    {
        var r = new ProtoReader(body);
        ProtoReader? objects = null;
        bool error = false;
        for (int f; (f = r.Next()) != 0;)
            if (f == 2) objects = r.Message();
            else if (f == 1)
            {
                error = true;
                r.Skip();
            }
            else r.Skip();
        if (objects is null) throw new LensException(error ? "server error" : "no objects response");

        var size = (width, height);
        var lines = new List<(List<string> text, List<LensBox> boxes)>();
        var gleams = new List<(string? text, uint fore, uint back)>();
        string language = "";
        for (int f; (f = objects.Next()) != 0;)
            if (f == 3) language = Text(objects.Message(), lines, size);
            else if (f == 4) gleams.Add(Gleam(objects.Message()));
            else objects.Skip();

        var paragraphs = new List<LensParagraph>(lines.Count);
        for (int i = 0; i < lines.Count; i++)
        {
            var (text, fore, back) = i < gleams.Count ? gleams[i] : (null, 0u, 0u);
            paragraphs.Add(new LensParagraph(lines[i].text, lines[i].boxes, text, fore, back));
        }
        return new LensReading(paragraphs, language);
    }

    /// Text: its paragraphs into `into`; → its content_language.
    private static string Text(ProtoReader text, List<(List<string>, List<LensBox>)> into, (int w, int h) size)
    {
        string language = "";
        for (int f; (f = text.Next()) != 0;)
            if (f == 1)
            {
                var layout = text.Message();
                for (int g; (g = layout.Next()) != 0;)
                    if (g == 1) into.Add(Paragraph(layout.Message(), size));
                    else layout.Skip();
            }
            else if (f == 2) language = text.Text();
            else text.Skip();
        return language;
    }

    private static (List<string>, List<LensBox>) Paragraph(ProtoReader p, (int w, int h) size)
    {
        var texts = new List<string>();
        var boxes = new List<LensBox>();
        for (int f; (f = p.Next()) != 0;)
            if (f == 2)
            {
                var (text, box) = Line(p.Message(), size);
                texts.Add(text);
                boxes.Add(box);
            }
            else p.Skip();
        return (texts, boxes);
    }

    /// A line: its words with the separators Lens keeps after them, and its box.
    private static (string, LensBox) Line(ProtoReader line, (int w, int h) size)
    {
        var sb = new StringBuilder();
        LensBox box = default;
        for (int f; (f = line.Next()) != 0;)
            if (f == 1)
            {
                var word = line.Message();
                for (int g; (g = word.Next()) != 0;)
                    if (g is 2 or 3) sb.Append(word.Text()); // plain_text, then text_separator
                    else word.Skip();
            }
            else if (f == 2) box = Geometry(line.Message(), size);
            else line.Skip();
        return (sb.ToString().Trim(), box);
    }

    private static LensBox Geometry(ProtoReader g, (int w, int h) size)
    {
        LensBox box = default;
        for (int f; (f = g.Next()) != 0;)
            if (f == 1) box = Box(g.Message(), size);
            else g.Skip();
        return box;
    }

    /// A box in shares of the picture: as Lens gives it when it is, else its pixels divided by the picture's size.
    private static LensBox Box(ProtoReader b, (int w, int h) size)
    {
        float cx = 0, cy = 0, w = 0, h = 0, turn = 0;
        int type = 0;
        for (int f; (f = b.Next()) != 0;)
            switch (f)
            {
                case 1: cx = b.Float(); break;
                case 2: cy = b.Float(); break;
                case 3: w = b.Float(); break;
                case 4: h = b.Float(); break;
                case 5: turn = b.Float(); break;
                case 6: type = b.Int(); break;
                default: b.Skip(); break;
            }
        if (type == Normalized || size.w <= 0 || size.h <= 0) return new LensBox(cx, cy, w, h, turn);
        return new LensBox(cx / size.w, cy / size.h, w / size.w, h / size.h, turn);
    }

    /// DeepGleamData: its translation when the status says it was made, with its first line's colours.
    private static (string?, uint, uint) Gleam(ProtoReader gleam)
    {
        (string?, uint, uint) found = (null, 0, 0);
        for (int f; (f = gleam.Next()) != 0;)
            if (f == 10) found = Translation(gleam.Message());
            else gleam.Skip();
        return found;
    }

    private static (string?, uint, uint) Translation(ProtoReader t)
    {
        int status = 0;
        string text = "";
        uint fore = 0, back = 0;
        bool styled = false;
        for (int f; (f = t.Next()) != 0;)
            if (f == 1)
            {
                var s = t.Message();
                for (int g; (g = s.Next()) != 0;)
                    if (g == 1) status = s.Int();
                    else s.Skip();
            }
            else if (f == 4) text = t.Text();
            else if (f == 5 && !styled)
            {
                styled = true;
                var line = t.Message();
                for (int g; (g = line.Next()) != 0;)
                    if (g == 3)
                    {
                        var style = line.Message();
                        for (int h; (h = style.Next()) != 0;)
                            if (h == 1) fore = (uint)style.UInt();
                            else if (h == 2) back = (uint)style.UInt();
                            else style.Skip();
                    }
                    else line.Skip();
            }
            else t.Skip();
        return (status == Success && text.Trim().Length > 0 ? text.Trim() : null, fore, back);
    }
}
