using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media.Imaging;
using Bloom.Core;
using Bloom.Search;

namespace Bloom.App;

/// The corner cards of what Bloom Lens did with an area, and what their buttons do. A card holds no pixels of the area
/// (LensShot reads them back from its file) but a small copy (NoticePicture).
internal sealed partial class Host
{
    private static string CaptureNotSaved => Tr("캡처를 저장하지 못했습니다", "Could not save the capture");

    private void OpenCaptureSettings() => OpenSettings("tools", Tr("캡처 저장 폴더", "Capture folder"));

    /// Copying and saving can fail independently. Keep the picture and the way to the file even when the clipboard is busy.
    internal Notice CopiedCard(LensShot l, BitmapSource picture, string? saved, bool copied = true)
    {
        var shot = WithoutPixels(l);
        Notice card = null!;
        var buttons = new List<(string Text, Action Run)>
        {
            // both open over the screen the card lies on: it goes first
            (Tr("그리기", "Draw"), () =>
            {
                if (ocrBusy) return; // another area is being picked or read: nothing opens now, and the card stays
                Notices.Drop(card);
                DrawOn(shot);
            }),
            (Tr("화면에 고정", "Pin to Screen"), () =>
            {
                Notices.Drop(card);
                Pin(shot);
            }),
        };
        buttons.Add(saved is null ? (Tr("설정 열기", "Open Settings"), OpenCaptureSettings) : ShowInFolder(saved));
        buttons.Add((Tr("최근 캡처", "Recent Captures"), () => OpenCaptures(card)));
        return card = new Notice(copied && saved is not null ? "done" : "limit", "", Launch.Copied(copied, Tr("캡처 복사 완료", "Capture Copied")),
            Size(l) + "\n" + (saved is null ? CaptureNotSaved : SavedIn(saved)),
            Buttons: buttons, Picture: NoticePicture.Of(picture, saved ?? l.Png, l.Png));
    }

    /// A capture saved at once (캡처 바로 저장).
    internal Notice SavedCard(LensShot l, BitmapSource picture, string file)
    {
        Notice card = null!;
        return card = new("done", "", Tr("캡처 저장 완료", "Capture Saved"), Size(l) + "\n" + SavedIn(file),
            Buttons: [(Tr("열기", "Open"), () => Launch.Open(file)), ShowInFolder(file), (Tr("최근 캡처", "Recent Captures"), () => OpenCaptures(card))],
            Picture: NoticePicture.Of(picture, file, l.Png));
    }

    private void OpenCaptures(Notice card)
    {
        Notices.Drop(card);
        if (Features.On("lens")) OpenView(Mode.Captures);
    }

    private static (string Text, Action Run) ShowInFolder(string file) => (Tr("폴더에서 보기", "Show in folder"), () => Launch.Reveal(file));

    private static string Size(LensShot l) => $"{l.Rect.Width} × {l.Rect.Height}";

    private static string SavedIn(string file)
    {
        string dir = Path.GetDirectoryName(file)!;
        return dir == Paths.Screenshots ? Tr("스크린샷 폴더에 저장", "Saved to Screenshots folder") : Tr($"{FolderName(dir)} 폴더에 저장", $"Saved to {FolderName(dir)}");
    }

    /// A text read from the screen that was copied (or couldn't be: `copied` false): how it starts, and what else to do
    /// with it. A click on the card opens the view with all of it.
    internal Notice TextCard(Ocr.OcrOutput r, bool copied, bool oneLine = false)
    {
        string done = oneLine ? Tr("한 줄로 복사 완료", "Copied as single line") : Tr("글자 복사 완료", "Text Copied");
        string words = oneLine ? OcrText.OneLine(r.Text) : r.Text;
        Notice card = null!;
        var buttons = new List<(string Text, Action Run)>
        {
            (Tr("번역", "Translate"), () =>
            {
                Notices.Drop(card);
                TranslateText(r.Text);
            }),
            (Tr("AI에게 묻기", "Ask AI"), () =>
            {
                Notices.Drop(card);
                AskAboutText(r.Text);
            }),
        };
        if (!oneLine || !copied)
            buttons.Add((Tr("한 줄로 복사", "Copy as single line"), () => Notices.Replace(card, TextCard(r, CopyOneLine(r.Text), oneLine: true))));
        return card = new Notice(copied ? "done" : "limit", "", Launch.Copied(copied, done), string.Join('\n', OcrText.FirstLines(words)),
            Click: () =>
            {
                LastOcr = r;
                OpenView(Mode.Ocr);
            },
            Buttons: buttons, Mark: copied ? G.Letters : null, Tip: Tr("클릭하면 전체 글자를 엽니다", "Click to open the whole text"));
    }

    /// A text read from the screen goes on the clipboard, which its card tells. Where no card shows, in front of a
    /// full-screen app, only a copy that failed is told: the view opens with the text.
    internal void CopyRead(Ocr.OcrOutput r)
    {
        LastOcr = r;
        bool copied = Launch.Copy(r.Text);
        if (Notices.Own(TextCard(r, copied)) || copied) return;
        OpenView(Mode.Ocr);
        Window.ShowToast(Launch.Copied(false, ""));
    }

    /// Nothing was read in the area; `failed`: the reading itself didn't work. The launcher tells it where no card shows.
    internal void NothingRead(bool failed)
    {
        string what = failed ? Tr("글자 인식 실패", "Text Recognition Failed") : Tr("인식된 글자 없음", "No text recognized");
        bool told = failed
            ? Notices.Result(false, "Bloom Lens", what, Tr("OCR 엔진과 인식 언어를 확인하세요", "Check the OCR engine and the recognition language"), Tr("OCR 설정", "OCR Settings"), () => OpenSettings("tools", Tr("인식 언어", "Recognition language")))
            : Notices.Result(null, Tr("다른 영역을 골라 보세요", "Try another area"), what, null, Tr("다시 고르기", "Pick Again"), () => StartLens("text"));
        if (told) return;
        Summon();
        Window.ShowToast(what);
    }

    // ---- a read text's actions, for its card and its view (Engine.OcrView) ----

    public void TranslateText(string text) => new Ocr.TranslateWindow(this, new Ocr.ScreenRect(0, 0, 0, 0), text, false).Show();

    public void AskAboutText(string text)
    {
        if (!Window.IsShowing) SummonInto(Mode.Chat);
        Window.ShowChat(Chats.New(), null, (Tr("화면 텍스트", "Screen Text"), "", text));
    }

    public static bool CopyOneLine(string text) => Launch.Copy(OcrText.OneLine(text));

    /// 화면에 고정: the area as a picture on top of everything, where it was taken.
    private void Pin(LensShot l) => new Ocr.PinWindow(this, l).Show();
}
