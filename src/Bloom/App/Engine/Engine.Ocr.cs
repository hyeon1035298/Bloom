using System.Collections.Generic;
using System.Globalization;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The text read from the screen: what to do with it (the text itself is in the preview pane).
internal sealed partial class Engine
{
    /// Bloom Lens: the area just picked (its picture on the right), and the nine things to do with it.
    public List<Section> LensView()
    {
        if (host.LastLens is not { } l)
            return [new("Bloom Lens")
            {
                Empty = new(G.Page, Tr("선택된 영역 없음", "No region selected"),
                    Steps: [new() { Title = Tr("영역 고르기", "Select region"), Run = () => host.StartLens("menu") }]),
            }];
        Search.Detail Preview()
        {
            var d = new Search.Detail { Image = l.Png };
            d.Add(Tr("영역", "Region"), $"{l.Rect.Width} × {l.Rect.Height}").Add(Tr("고른 때", "Selected at"), l.At.ToString("HH:mm:ss"));
            return d;
        }
        int shortcut = 0;
        ResultItem Item(string id, string title, string sub, char glyph, bool accent, string label, bool stay, string kind) => new()
        {
            Id = id,
            Kind = ItemKind.Lens,
            AccessoryKeys = (++shortcut).ToString(CultureInfo.InvariantCulture),
            Data = (System.Func<ResultItem, Ui.Row>)(static row => Ui.Row.Compact(row, accessory: true)),
            Title = title,
            Subtitle = sub,
            Icon = IconSpec.Of(glyph, accent),
            PrimaryLabel = label,
            StayOpen = stay,
            Run = () => _ = host.LensDo(kind),
            Detail = Preview,
        };
        var s = new Section("Bloom Lens");
        s.Items.Add(Item("lens:ask", Tr("AI에게 묻기", "Ask AI"), Tr("고른 화면을 AI에 보내 질문합니다 (사용량 1회)", "Send region to AI and ask (1 credit)"), G.Sparkle, true, Tr("묻기", "Ask"), true, "ask"));
        s.Items.Add(Item("lens:translate", Tr("번역", "Translate"), Tr("글자를 읽어 번역합니다 (사용량 1회)", "Read and translate text (1 credit)"), G.Globe, false, Tr("번역", "Translate"), false, "translate"));
        s.Items.Add(Item("lens:text", Tr("글자 복사", "Copy text"), Tr("글자를 복사합니다. 이 PC에서 인식하며 AI 사용량은 없습니다.", "Copy recognized text locally. No AI usage"), G.Copy, false, Tr("복사", "Copy"), true, "text"));
        s.Items.Add(Item("lens:live", Tr("실시간 번역", "Live Translate"), Tr("이 영역을 계속 읽어 바뀔 때만 번역합니다 (사용량 계속)", "Continuously translate when text in this region changes (ongoing usage)"), G.Refresh, false, Tr("시작", "Start"), false, "live"));
        s.Items.Add(Item("lens:pin", Tr("화면에 고정", "Pin to screen"), Tr("영역을 그림으로 맨 위에 띄웁니다. 끌어서 이동, 휠로 크기 조절", "Pin region as an always-on-top image. Drag to move, scroll to resize"), G.Pin, false, Tr("고정", "Pin"), false, "pin"));
        s.Items.Add(Item("lens:capture", Tr("캡처", "Capture"), Tr("이 영역을 그림으로 복사합니다. Ctrl+V로 어디든 붙여넣기", "Copy region as an image. Paste anywhere with Ctrl+V"), G.Camera, false, Tr("복사", "Copy"), false, "capture"));
        s.Items.Add(Item("lens:palette", Tr("컬러 팔레트", "Color Palette"), Tr("이 영역의 색을 뽑아 팔레트로 만듭니다. PC 안에서 처리하며 AI 사용량은 없습니다.", "Extract a color palette from this region locally. No AI usage"), G.Palette, false, Tr("만들기", "Create"), true, "palette"));
        s.Items.Add(Item("lens:record", Tr("화면 녹화", "Screen Recording"), Tr("이 영역을 영상으로 녹화해 동영상 › Screen Recordings에 저장합니다", "Record this region as video and save to Videos › Screen Recordings"), G.Video, false, Tr("녹화", "Record"), false, "record"));
        s.Items.Add(Item("lens:google", Tr("구글 이미지 검색", "Google Image Search"), Tr("이 영역을 Google 렌즈로 검색합니다. 이미지가 Google로 전송됩니다", "Search this region with Google Lens. The image is sent to Google"), G.Search, false, Tr("검색", "Search"), false, "google"));
        if (Features.On("board"))
        {
            // 보드: the area as an image card on the board in front, else the latest, else a new one
            s.Items.Add(new ResultItem
            {
                Id = "lens:board",
                Kind = ItemKind.Lens,
                Title = Tr("보드로 보내기", "Send to board"),
                Subtitle = Tr("이 영역을 이미지 카드로 보드에 놓습니다. 앞에 있는 보드, 없으면 최근 보드나 새 보드에 들어갑니다", "Place this region on a board as an image card. Uses the front board, else the latest or a new one"),
                Icon = IconSpec.Of(G.Board),
                PrimaryLabel = Tr("보내기", "Send"),
                Run = () => host.SendImageToBoard(l.Png),
                Detail = Preview,
            });
        }
        if (Settings.Current.LabOn)
        {
            // 디자인 실험실: the area as the input of a new experiment, its kind picked in a small list
            string sendTitle = Tr("실험실로 보내기", "Send to Design Lab");
            s.Items.Add(new ResultItem
            {
                Id = "lens:lab",
                Kind = ItemKind.Lens,
                Title = sendTitle,
                Subtitle = Tr("이 영역으로 Image to Prompt나 Device Frames 작업을 시작합니다", "Start a new Image to Prompt or Device Frames job with this region"),
                Icon = IconSpec.Of(G.Palette),
                PrimaryLabel = Tr("고르기", "Choose"),
                StayOpen = true,
                Run = () => host.Window.OpenChoices(sendTitle, new List<ActionItem>
                {
                    new() { Title = Ui.LabKindText.Name(Lab.LabKind.ImagePrompt), Glyph = Ui.LabKindText.Glyph(Lab.LabKind.ImagePrompt), Run = () => host.SendToLab(Lab.LabKind.ImagePrompt, new[] { l.Png }) },
                    new() { Title = Ui.LabKindText.Name(Lab.LabKind.Frames), Glyph = Ui.LabKindText.Glyph(Lab.LabKind.Frames), Run = () => host.SendToLab(Lab.LabKind.Frames, new[] { l.Png }) },
                }),
                Detail = Preview,
            });
        }
        var again = new Section(null);
        again.Items.Add(new ResultItem { Id = "lens:again", Kind = ItemKind.Lens, Title = Tr("다른 영역 고르기", "Select another region"), Icon = IconSpec.Of(G.Page), PrimaryLabel = Tr("고르기", "Select"), Run = () => host.StartLens("menu"), Detail = Preview });
        return new List<Section> { s, again };
    }

    public List<Section> OcrView()
    {
        string engine = host.LastOcr?.Engine == Ocr.Ocr.WindowsEngine ? "Windows OCR" : "RapidOCR"; // the engine that read it, named as in 설정
        var s = new Section(Tr("읽은 글자", "Recognized Text"), host.LastOcr is { } o ? Tr($"{o.Lines.Count}줄", $"{o.Lines.Count} lines") : null);
        if (host.LastOcr is not { } r)
        {
            s.Empty = new(G.Info, Tr("인식된 글자 없음", "No text recognized"));
            return new List<Section> { s };
        }
        string text = r.Text;
        static string Language(string tag)
        {
            if (string.IsNullOrWhiteSpace(tag)) return tag;
            try { return CultureInfo.GetCultureInfo(tag).NativeName; }
            catch (CultureNotFoundException) { return tag; }
        }
        Search.Detail Preview()
        {
            var d = new Search.Detail { Text = text };
            d.Add(Tr("줄", "Lines"), Tr($"{r.Lines.Count}줄", $"{r.Lines.Count} lines")).Add(Tr("글자 수", "Characters"), Tr($"{text.Length:#,0}자", $"{text.Length:#,0} chars"))
                .Add(Tr("인식 언어", "Recognition language"), Language(r.Language)).Add(Tr("인식 엔진", "Recognition engine"), engine);
            return d;
        }
        ResultItem Item(string id, string title, string? sub, char glyph, bool accent, string label, System.Action run, bool stay = false) => new()
        {
            Id = id,
            Kind = ItemKind.Ocr,
            Title = title,
            Subtitle = sub,
            Icon = IconSpec.Of(glyph, accent),
            PrimaryLabel = label,
            Run = run,
            StayOpen = stay,
            Detail = Preview,
        };
        s.Items.Add(Item("ocr:copy", Tr("글자 복사", "Copy text"), Settings.Current.OcrCopy ? Tr("복사 완료", "Copied") : null, G.Copy, false, Tr("복사", "Copy"), () => Launch.Copy(text)));
        s.Items.Add(Item("ocr:translate", Tr("번역하기", "Translate"), Tr("Claude/ChatGPT 사용량 1회", "1 Claude/ChatGPT credit"), G.Globe, false, Tr("번역", "Translate"), () => host.TranslateText(text)));
        s.Items.Add(Item("ocr:ai", Tr("AI에게 이 글로 묻기", "Ask AI about this text"), null, G.Sparkle, true, Tr("묻기", "Ask"), () => host.AskAboutText(text), stay: true));
        s.Items.Add(Item("ocr:oneline", Tr("한 줄로 복사", "Copy as single line"), Tr("줄바꿈을 띄어쓰기로", "Replace line breaks with spaces"), G.Copy, false, Tr("복사", "Copy"), () => Host.CopyOneLine(text)));
        s.Items.Add(Item("ocr:again", Tr("다른 영역 고르기", "Select another region"), null, G.Page, false, Tr("다시 고르기", "Reselect"), () => host.StartLens("menu")));
        return new List<Section> { s };
    }
}
